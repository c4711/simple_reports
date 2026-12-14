using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Xml.Linq;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Processing;
using Xunit;
using static SimpleReports.CrystalBridge.Tests.Ras;

namespace SimpleReports.CrystalBridge.Tests
{
    /// <summary>T-CB-03: RAS XML → report definition.</summary>
    public sealed class ConverterTests
    {
        // ------------------------------------------------------------------ units, page, options

        [Theory]
        [InlineData(0, "0")]
        [InlineData(1, "0.05")]
        [InlineData(20, "1")]
        [InlineData(567, "28.35")]
        [InlineData(-30, "-1.5")]
        [InlineData(16838, "841.9")]
        public void TwipsBecomePointsExactly(int twips, string pt) => Assert.Equal(pt, RasUnits.Pt(twips));

        [Theory]
        [InlineData("255", "#FF0000")]
        [InlineData("16711680", "#0000FF")]
        [InlineData("16777132", "#ACFFFF")]
        [InlineData("-1", null)]
        [InlineData("4294967295", null)]
        public void ColorsAreStoredBlueGreenRed(string ras, string? color) => Assert.Equal(color, RasUnits.Color(ras));

        [Fact]
        public void PageSizesAndOptions()
        {
            XElement Page(XElement po, string options = "") => Convert(Dump(Database(""), Def(), Areas(), po, options)).Report.Root!.Element(Converter.Ns + "Page")!;
            Assert.Equal("A4 portrait 14.2 17 0.05 28.35", Attributes(Page(PrintOptions()), "size", "orientation", "margins"));
            Assert.Equal("FanfoldGerman landscape", Attributes(Page(PrintOptions("PaperFanfoldStdGerman", "Landscape")), "size", "orientation"));
            // a custom size is written in portrait orientation
            Assert.Equal("- 170.05 235.35", Attributes(Page(PrintOptions("User", "Landscape", 3800, 3116)), "size", "width", "height"));
            // WP15-3: DissociatePageSizeAndPrinterPaperSize=true with custom label dimensions overrides a named PaperA4
            XElement dissocLabel = PrintOptions("PaperA4", "Landscape", 5670, 3119);
            dissocLabel.Add(new XElement(dissocLabel.Name.Namespace + "DissociatePageSizeAndPrinterPaperSize", "true"));
            Assert.Equal("- 170.2 328.85 landscape", Attributes(Page(dissocLabel), "size", "width", "height", "orientation"));

            Conversion c = Convert(Dump(Database(""), Def(), Areas(), PrintOptions("Default"), Flags("ConvertOtherNullsToDefault EnableUseCaseInsensitiveSQLData EnableSelectDistinctRecords")));
            Assert.Equal("true - true", Attributes(c.Report.Root!.Element(Converter.Ns + "Options")!, "caseInsensitiveStrings", "convertNullToDefault", "convertOtherNullsToDefault"));
            Assert.Contains("printer default paper", Items(c, LogLevel.Approximated));
            Assert.Contains("select distinct records", Items(c, LogLevel.Unsupported));
        }

        // ------------------------------------------------------------------ data

        [Fact]
        public void TablesHoldAllSupportedFieldsForRuntimeSelection()
        {
            // WP15-1: declare every supported column of a table so host runtime RecordSelection (H4)
            // can filter on columns not placed on the report canvas; unused unsupported types (BLOB/memo)
            // are skipped without error, while used unsupported types still report Unsupported.
            Conversion c = Convert(Dump(
                Database(TableNamed("host.dbo.orders", "o", "*no:xsd:long", "Sorted:xsd:dateTime", "inFormula:xsd:string", "commented:xsd:string", "unused:xsd:string", "blob:xsd:base64Binary")),
                Def(Formula("f", "xsd:string", "{O.INFORMULA} // {o.commented}\n& \"{o.unused}\""), sorts: Sort("o", "sorted")), Areas()));
            XElement table = Checked(c).Descendants(Converter.Ns + "Table").Single();
            Assert.Equal("orders o", Attributes(table, "name", "alias"));
            Assert.Equal(new[] { "commented string", "inFormula string", "no number", "Sorted datetime", "unused string" }, table.Elements().Select(f => Attributes(f, "name", "type")));

            Conversion usedBlob = Convert(Dump(
                Database(TableNamed("host.dbo.orders", "o", "*blob:xsd:base64Binary")),
                Def(), Areas()));
            Assert.Contains("field type xsd:base64Binary", Items(usedBlob, LogLevel.Unsupported));
        }

        [Fact]
        public void LinkTypes()
        {
            string tables = Table("a", "x:xsd:long", "y:xsd:long") + Table("b", "x:xsd:long", "y:xsd:long") + Table("c", "x:xsd:long") + Table("d", "x:xsd:long");
            Conversion c = Convert(Dump(Database(tables, Link("a", "b", "EqualJoin", "x=x", "y=y") + Link("a", "c", "LeftOuterJoin", "x=x") + Link("d", "a", "RightOuterJoin", "x=x")), Def(), Areas()));
            Assert.Equal(new[] { "a.x b.x - -", "a.y b.y - -", "a.x c.x leftOuter -", "a.x d.x leftOuter -" }, All(Checked(c), "Link").Select(l => Attributes(l, "from", "to", "type", "enforced")));
            Assert.Contains("right outer link", Items(c, LogLevel.Approximated));

            c = Convert(Dump(Database(tables, Link("a", "b", "Advance", "x=x", "y=y")), Def(), Areas()));
            Assert.Contains("link with operators other than = (\"Advance\")", Items(c, LogLevel.Unsupported));
        }

        [Fact]
        public void TablesMissingInCrystalsQueryAreNotEnforced()
        {
            // AD41: the SQL Crystal generates leaves out a table linked "Not Enforced"
            ReportDump dump = Dump(Database(Table("a", "x:xsd:long") + Table("b", "x:xsd:long") + Table("c", "x:xsd:long"), Link("a", "b", "EqualJoin", "x=x") + Link("a", "c", "EqualJoin", "x=x")), Def(), Areas());
            dump.Main.Sql = " SELECT \"a\".\"x\"\n FROM   \"db\".\"dbo\".\"a\" \"a\" INNER JOIN \"db\".\"dbo\".\"c\" \"c\" ON \"a\".\"x\"=\"c\".\"x\"\n WHERE \"a\".\"x\"=1";
            Conversion c = Convert(dump);
            Assert.Equal(new[] { "b.x false", "c.x -" }, All(Checked(c), "Link").Select(l => Attributes(l, "to", "enforced")));
            Assert.Equal(new[] { "link not enforced" }, Items(c, LogLevel.Warning));

            dump.Main.Sql = null;
            c = Convert(dump, new ConversionOptions { ExpectSql = true });
            Assert.Equal(new[] { "unenforced links not checked" }, Items(c, LogLevel.Warning));

            // nothing is open when every linked table has a field that is printed (WP26.1)
            System.Xml.Linq.XElement results = Node("X", "<ResultFields>" + Field("DBField", "x", "xsd:string", "a") + Field("DBField", "x", "xsd:string", "b") + "</ResultFields>").Elements().Single();
            results.Remove();   // Add would copy an element that has a parent
            dump.Main.DataDefinition.Add(results);
            c = Convert(dump, new ConversionOptions { ExpectSql = true });
            Assert.Equal(new[] { "unenforced links not checked" }, Items(c, LogLevel.Warning));   // c is not printed
            results.Add(Node("X", Field("DBField", "x", "xsd:string", "c")).Elements().Single());
            Assert.Empty(Items(Convert(dump, new ConversionOptions { ExpectSql = true }), LogLevel.Warning));
        }

        // ------------------------------------------------------------------ definitions

        [Fact]
        public void GroupsSortsAndRunningTotals()
        {
            string of = Field("DBField", "n", "xsd:decimal", "t", element: "SummarizedField");
            string totals =
                "<Field><Name>a</Name>" + of + "<Operation>Sum</Operation><EvaluateConditionType>OnFormula</EvaluateConditionType><ResetConditionType>OnChangeOfGroup</ResetConditionType><EvaluateCondition VariantType=\"String\">{t.n}&lt;&gt;2</EvaluateCondition>"
                + "<ResetCondition xsi:type=\"CrystalReports.Group\">" + Field("DBField", "g", "xsd:string", "t", element: "ConditionField") + "</ResetCondition></Field>"
                + "<Field><Name>b</Name>" + of + "<Operation>Maximum</Operation><EvaluateConditionType>OnChangeOfField</EvaluateConditionType><ResetConditionType>NoCondition</ResetConditionType>" + Field("DBField", "h", "xsd:string", "t", element: "EvaluateCondition") + "</Field>"
                + "<Field><Name>c</Name>" + of + "<Operation>Count</Operation><EvaluateConditionType>OnFormula</EvaluateConditionType><EvaluateCondition VariantType=\"String\">// nothing</EvaluateCondition></Field>"
                + "<Field><Name>d</Name>" + of + "<Operation>Variance</Operation></Field>";
            Conversion c = Convert(Dump(Database(Table("t", "g:xsd:string", "h:xsd:string", "n:xsd:decimal", "d:xsd:date")),
                Def(groups: Group("t", "g") + Group("t", "d", "xsd:date", "Daily"), sorts: Sort("t", "g", descending: true) + Sort("t", "d") + Sort("t", "h", descending: true), totals: totals),
                Areas(Area("Group", "Header", "KeepGroupTogether RepeatGroupHeader", "", Section("GH1", 200)), Area("Group", "Header", "", "", Section("GH2", 200)),
                    Area("Group", "Footer", "", "", Section("GF2", 200)), Area("Group", "Footer", "", "", Section("GF1", 200)))));
            XElement r = Checked(c);
            Assert.Equal(new[] { "G1 {t.g} desc true", "G2 {t.d} - -" }, All(r, "Group").Select(g => Attributes(g, "name", "on", "sort", "keepTogether")));
            Assert.Equal(new[] { "{t.h} desc" }, All(r, "By").Select(b => Attributes(b, "field", "direction")));   // the group keys sort by themselves
            Assert.Equal(new[] { "GH1 G1 true", "GH2 G2 -" }, All(r, "GroupHeader").Select(s => Attributes(s, "name", "group", "repeatOnNewPage")));
            Assert.Equal(new[] { "GF2 G2", "GF1 G1" }, All(r, "GroupFooter").Select(s => Attributes(s, "name", "group")));
            Assert.Equal(new[] { "a sum {t.n} formula {t.n}<>2 group G1", "b maximum {t.n} change - - -", "c count {t.n} - - - -" },
                All(r, "RunningTotal").Select(t => Attributes(t, "name", "fn", "of", "evaluate", "evaluateFormula", "reset", "resetGroup")));
            Assert.Equal(new[] { "running total Variance" }, Items(c, LogLevel.Unsupported));
        }

        [Fact]
        public void DailyGroupsOnDateTimesGroupByDate()
        {
            Conversion c = Convert(Dump(Database(Table("t", "dt:xsd:dateTime", "n:xsd:decimal")), Def(groups: Group("t", "dt", "xsd:dateTime", "Daily")), Areas()));
            Assert.Equal("Date({t.dt})", (string?)All(Checked(c), "Group").Single().Attribute("on"));
            c = Convert(Dump(Database(Table("t", "dt:xsd:dateTime")), Def(groups: Group("t", "dt", "xsd:dateTime", "Monthly")), Areas()));
            Assert.Equal(new[] { "date group condition Monthly" }, Items(c, LogLevel.Unsupported));
        }

        [Fact]
        public void DuplicateFormulasKeepTheOneInUse()
        {
            Conversion c = Convert(Dump(Database(Table("t", "n:xsd:decimal")), Def(Formula("F", "xsd:decimal", "{t.n}", 0) + Formula("f", "xsd:decimal", "{t.n} + 1", 2)), Areas()));
            Assert.Equal("{t.n} + 1", All(Checked(c), "Formula").Single().Value);
            Assert.Equal(new[] { "duplicate formula name" }, Items(c, LogLevel.Warning));
        }

        // ------------------------------------------------------------------ sections

        [Fact]
        public void ConditionalSlotsAreReadByName()
        {
            Conversion c = Convert(Dump(Database(Table("t", "n:xsd:decimal")), Def(), Areas(Area("Details", "Details", "", "",
                Section("D", 400, "Suppress NewPageAfter", Conditions("EnableNewPageAfter", "{t.n} > 1", "EnableSuppress", "// only a comment", "BackgroundColor", "if {t.n} = 1 then crYellow", "EnableClampPageFooter", "true")),
                Section("E", 400, "SuppressIfBlank KeepTogether")))));
            XElement r = Checked(c);
            XElement d = All(r, "Details").First();
            Assert.Equal("true - -", Attributes(d, "suppress", "newPageAfter", "keepTogether"));   // a formula replaces the design value, a comment does not
            Assert.Equal(new[] { "newPageAfter {t.n} > 1", "backColor if {t.n} = 1 then \"#FFFF00\"" }, d.Elements(Converter.Ns + "Conditional").Select(x => (string?)x.Attribute("property") + " " + x.Value));
            Assert.Equal("true true", Attributes(All(r, "Details").Last(), "suppressBlank", "keepTogether"));
            Assert.Equal(new[] { "conditional EnableClampPageFooter" }, Items(c, LogLevel.Unsupported));
        }

        [Fact]
        public void HiddenAreasAndAreaSuppressFormulas()
        {
            Conversion c = Convert(Dump(Database(Table("t", "n:xsd:decimal")), Def(), Areas(
                Area("Report", "Header", "Hide", "", Section("RH", 400, "", Conditions("EnableSuppress", "{t.n} = 1"))),
                Area("Page", "Header", "", Conditions("EnableSuppress", "PageNumber = 1 // first"), Section("PHa", 200), Section("PHb", 200, "", Conditions("EnableSuppress", "{t.n} = 2")), Section("PHc", 200, "Suppress")))));
            XElement r = Checked(c);
            XElement header = All(r, "ReportHeader").Single();
            Assert.Equal("true", (string?)header.Attribute("suppress"));
            Assert.Empty(header.Elements());
            XElement[] page = All(r, "PageHeader").ToArray();
            Assert.Equal("PageNumber = 1 // first", page[0].Value);
            Assert.Equal("(PageNumber = 1 // first\n) or ({t.n} = 2\n)", page[1].Value.Replace("\r\n", "\n"));
            Assert.Equal("true", (string?)page[2].Attribute("suppress"));
            Assert.Empty(page[2].Elements());
        }

        [Fact]
        public void AreaKeepTogetherAndPrintAtBottom()
        {
            Conversion c = Convert(Dump(Database(Table("t", "g:xsd:string")), Def(groups: Group("t", "g")), Areas(
                Area("Page", "Header", "KeepTogether", "", Section("PH", 200)), Area("Group", "Header", "", "", Section("GH", 200)),
                Area("Group", "Footer", "KeepTogether PrintAtBottomOfPage", "", Section("GFa", 200), Section("GFb", 200)), Area("Page", "Footer", "PrintAtBottomOfPage", "", Section("PF", 200)))));
            XElement r = Checked(c);
            Assert.Null(All(r, "PageHeader").Single().Attribute("areaKeepTogether"));
            Assert.Equal(new[] { "true true", "- true" }, All(r, "GroupFooter").Select(s => Attributes(s, "areaKeepTogether", "printAtBottomOfPage")));
            Assert.Null(All(r, "PageFooter").Single().Attribute("printAtBottomOfPage"));
        }

        /// <summary>The page break rules of areas, checked with Crystal's printed output (doc/checks/WP13_crystalbridge.md).</summary>
        [Fact]
        public void AreaBreaks()
        {
            string[] Breaks(string kind, string group, params string[] areas)
            {
                XElement r = Checked(Convert(Dump(Database(Table("t", "g:xsd:string")), Def(groups: group), Areas(areas))));
                return All(r, kind).Select(s => Attributes(s, "name", "height", "newPageBefore", "newPageAfter", "resetPageNumberAfter", "suppress")
                    + string.Concat(s.Elements(Converter.Ns + "Conditional").Select(x => " " + (string?)x.Attribute("property") + "=" + x.Value))).ToArray();
            }
            string g = Group("t", "g"), header = Area("Group", "Header", "", "", Section("GH", 200));

            Assert.Equal(new[] { "GFa 10 - - true -", "GFb 10 - true true -" },
                Breaks("GroupFooter", g, header, Area("Group", "Footer", "NewPageAfter ResetPageNumberAfter", "", Section("GFa", 200), Section("GFb", 200))));
            // the area breaks although its last section does not print: an empty section carries the break
            Assert.Equal(new[] { "GF 10 - - - true", "GroupFooterArea_after 0 - true - -" },
                Breaks("GroupFooter", g, header, Area("Group", "Footer", "NewPageAfter", "", Section("GF", 200, "Suppress"))));
            Assert.Equal(new[] { "GF 10 - - - true", "GroupFooterArea_after 0 - true - -" },
                Breaks("GroupFooter", g, header, Area("Group", "Footer", "NewPageAfter Suppress", "", Section("GF", 200))));
            Assert.Equal(new[] { "GroupHeaderArea_before 0 true - - -", "GH 10 - - - - suppressBlank={t.g} = \"\"" },
                Breaks("GroupHeader", g, Area("Group", "Header", "NewPageBefore", "", Section("GH", 200, "", Conditions("EnableSuppressIfBlank", "{t.g} = \"\""))), Area("Group", "Footer", "", "", Section("GF", 200))));
            // a formula of the area replaces its design value and joins the section's own flag
            Assert.Equal(new[] { "Da 10 - - - -", "Db 10 - - - - newPageAfter=(OnFirstRecord\n) or (OnLastRecord\n)" },
                Breaks("Details", "", Area("Details", "Details", "NewPageAfter", Conditions("EnableNewPageAfter", "OnLastRecord"), Section("Da", 200), Section("Db", 200, "", Conditions("EnableNewPageAfter", "OnFirstRecord")))));
            // report header and footer: only with something to print; defaults without effect
            Assert.Equal(new[] { "RH 10 - true - -" }, Breaks("ReportHeader", "", Area("Report", "Header", "NewPageBefore NewPageAfter", "", Section("RH", 200))));
            Assert.Equal(new[] { "RH 10 - - - true" }, Breaks("ReportHeader", "", Area("Report", "Header", "NewPageAfter Hide", "", Section("RH", 200))));
            Assert.Equal(new[] { "RFa 10 - - - true", "RFb 10 true - - -" }, Breaks("ReportFooter", "", Area("Report", "Footer", "NewPageBefore NewPageAfter", "", Section("RFa", 200, "Suppress"), Section("RFb", 200))));
            Assert.Equal(new[] { "PF 10 - - - -" }, Breaks("PageFooter", "", Area("Page", "Footer", "NewPageAfter", "", Section("PF", 200))));
        }

        [Fact]
        public void ABreakOfASuppressedAreaPrintsAsInCrystal()
        {
            // Crystal: three groups with a suppressed footer whose area has "New Page After" print on three pages.
            Conversion c = Convert(Dump(Database(Table("t", "g:xsd:string")), Def(groups: Group("t", "g")), Areas(
                Area("Group", "Header", "", "", Section("GH", 200)),
                Area("Details", "Details", "", "", Section("D", 200, "", "", FieldObject("f", "{t.g}", "xsd:string"))),
                Area("Group", "Footer", "NewPageAfter", "", Section("GF", 200, "Suppress")),
                Area("Report", "Footer", "Hide", "", Section("RF", 200)))));
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sr-cb-" + Guid.NewGuid().ToString("N") + ".report.xml");
            try
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) }));
                Assert.True(ConversionCheck.Write(c, path, processor, German));
                RenderResult result = processor.Render(processor.Load(path), new RenderRequest(German, Now),
                    new InMemoryDataProvider(RowSource.FromJson("[{\"t.g\":\"A\"},{\"t.g\":\"A\"},{\"t.g\":\"B\"},{\"t.g\":\"C\"}]")), CancellationToken.None);
                Assert.Equal(3, result.PageModel!.Pages.Count);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        // ------------------------------------------------------------------ elements

        [Fact]
        public void TextKeepsItsFontAndDropsBlanksInAnotherFont()
        {
            string Run(string font, string text) => "<Element xsi:type=\"CrystalReports.ParagraphTextElement\"><FontColor><Color>255</Color><Font><Name>" + font + "</Name><Size.Low>95000</Size.Low><Bold>true</Bold></Font></FontColor><Text>" + text + "</Text></Element>";
            Conversion c = Convert(Details(Object("TextObject", "T", "<Border><TopLineStyle>Single</TopLineStyle><RightLineStyle>NoLine</RightLineStyle><BottomLineStyle>Dash</BottomLineStyle><LeftLineStyle>Double</LeftLineStyle><BackColor>65535</BackColor></Border>"
                + "<Paragraphs><Paragraph><Alignment>Right</Alignment><Elements>" + Run("Arial", "one") + Run("Consolas", " ") + "</Elements></Paragraph><Paragraph><Elements>" + Run("Arial", "two") + "</Elements></Paragraph></Paragraphs>",
                left: 100, top: 20, width: 4000, height: 300, format: "<CanGrow>true</CanGrow>")));
            XElement t = All(Checked(c), "Text").Single();
            Assert.Equal("T 5 1 200 15 true right Arial 9.5pt true #FF0000 #FFFF00 solid none dash double",
                Attributes(t, "name", "x", "y", "w", "h", "canGrow", "align", "font", "size", "bold", "color", "backColor", "border"));
            Assert.Equal("one\ntwo", t.Value.Replace("\r\n", "\n"));
            Assert.Equal(new[] { "blank text in another font dropped" }, Items(c, LogLevel.Approximated));
        }

        [Theory]
        [InlineData(false, "true")]
        [InlineData(true, null)]
        [InlineData(null, null)]
        public void AnEmptyRunWithoutPrintoutSetsSuppressIfNoRecords(bool? printed, string? expected)
        {
            // AD46: RAS does not show "Suppress Printing If No Records"; a run without records that prints nothing does.
            Conversion c = Convert(Details(TextObject("T", "x")), new ConversionOptions { PrintsWithoutRecords = printed });
            Assert.Equal(expected, (string?)All(Checked(c), "Options").SingleOrDefault()?.Attribute("suppressIfNoRecords"));
        }

        [Fact]
        public void ArialW1BecomesMicrosoftSansSerif()
        {
            // T-LAY-20 (Q35): Crystal draws the printer font "Arial (W1)" of two host reports as Microsoft Sans Serif (WP26.2).
            Conversion c = Convert(Details(TextObject("T", "x").Replace("<Name>Arial</Name>", "<Name>Arial (W1)</Name>")));
            Assert.Equal("Microsoft Sans Serif", (string?)All(Checked(c), "Text").Single().Attribute("font"));
            Assert.Equal(new[] { "font \"Arial (W1)\"" }, Items(c, LogLevel.Approximated));
        }

        [Theory]
        [InlineData("{t.n}", "xsd:decimal", "{t.n}", "right", "#,##0.00")]
        [InlineData("{t.i}", "xsd:long", "{t.i}", "right", "#,##0")]
        [InlineData("{t.g}", "xsd:string", "{t.g}", "-", "-")]
        [InlineData("{t.d}", "xsd:date", "{t.d}", "-", "dd.MM.yyyy")]
        [InlineData("{t.dt}", "xsd:dateTime", "{t.dt}", "-", "dd.MM.yyyy  HH:mm:ss")]
        [InlineData("PageNumber", "xsd:unsignedLong", "PageNumber", "right", "#,##0")]
        [InlineData("PageNofM", "xsd:string", "PageNofM", "-", "-")]
        [InlineData("Sum ({t.n})", "xsd:decimal", "Sum ({t.n})", "right", "#,##0.00")]
        public void FieldSourcesAndDefaults(string source, string type, string value, string align, string format)
        {
            XElement f = All(Checked(Convert(Details(FieldObject("F", source, type)))), "Field").Last();
            Assert.Equal(value + " " + align + " " + format, Attributes(f, "value", "align", "format"));
        }

        [Fact]
        public void FieldsWithoutCounterpartBecomeText()
        {
            ReportDump dump = Details(FieldObject("A", "FileAuthor", "xsd:string"), FieldObject("B", "GroupSelection", "xsd:string"));
            dump.Author = "Someone";
            Conversion c = Convert(dump);
            Assert.Equal(new[] { "A Someone", "B " }, All(Checked(c), "Text").Select(t => (string?)t.Attribute("name") + " " + t.Value));
            Assert.Equal(new[] { "special field FileAuthor" }, Items(c, LogLevel.Approximated));
            Assert.Equal(new[] { "field source" }, Items(c, LogLevel.Unsupported));
        }

        [Fact]
        public void ConditionalFontsAndColors()
        {
            string font = "<FontColor>" + Conditions("Color", "if {t.n} < 0 then crRed else crBlack", "Style", "if {t.n} = 1 then crBoldItalic else crRegular", "Underline", "{t.n} = 2") + "<Font><Name>Arial</Name><Size.Low>100000</Size.Low></Font></FontColor>";
            XElement f = All(Checked(Convert(Details(FieldObject("F", "{t.n}", "xsd:decimal", font)))), "Field").Last();
            Assert.Equal(new[]
            {
                "color if {t.n} < 0 then \"#FF0000\" else \"#000000\"", "bold if {t.n} = 1 then True else False", "italic if {t.n} = 1 then True else False", "underline {t.n} = 2",
            }, f.Elements().Select(x => (string?)x.Attribute("property") + " " + x.Value));
        }

        [Fact]
        public void LinesAndBoxes()
        {
            const string border = "<Border><TopLineStyle>Single</TopLineStyle><BorderColor>255</BorderColor><BackColor>16777132</BackColor></Border>";
            Conversion c = Convert(Dump(Database(""), Def(), Areas(Area("Details", "Details", "", "",
                Section("Da", 400, "", "",
                    Object("LineObject", "L", border + "<EndSectionName>Db</EndSectionName><LineThickness>0</LineThickness><Right>100</Right><Bottom>60</Bottom>", left: 100, top: 20),
                    Object("BoxObject", "B", border + "<EndSectionName>Da</EndSectionName><LineThickness>20</LineThickness><Right>500</Right><Bottom>220</Bottom><CornerEllipseWidth>80</CornerEllipseWidth><CornerEllipseHeight>100</CornerEllipseHeight>", left: 100, top: 20),
                    Object("BoxObject", "S", border + "<EndSectionName>Db</EndSectionName><LineThickness>20</LineThickness><Right>500</Right><Bottom>220</Bottom>", left: 100, top: 20)),
                Section("Db", 400)))));
            XElement r = Checked(c);
            Assert.Equal("5 1 5 3 Db 0.5 #FF0000", Attributes(All(r, "Line").Single(), "x1", "y1", "x2", "y2", "toSection", "width", "color"));
            Assert.Equal("5 1 20 10 - 1 #ACFFFF 2", Attributes(All(r, "Box").First(), "x", "y", "w", "h", "toSection", "width", "backColor", "cornerRadius"));
            Assert.Equal("5 1 20 11 Db", Attributes(All(r, "Box").Last(), "x", "y", "w", "h", "toSection"));   // the bottom edge, from the top of Db
        }

        [Fact]
        public void PicturesNeedTheirFile()
        {
            ReportDump dump = Details(Object("PictureObject", "P", ""), Object("PictureObject", "Q", ""));
            var options = new ConversionOptions();
            options.Pictures["main/P"] = "r_P.png";
            Conversion c = Convert(dump, options);
            Assert.Equal("P r_P.png", Attributes(c.Report.Descendants(Converter.Ns + "Image").Single(), "name", "src"));
            Assert.Equal(new[] { "picture not extracted" }, Items(c, LogLevel.Unsupported));
        }

        // ------------------------------------------------------------------ subreports

        [Fact]
        public void SubreportLinksFilterOnlyWithTheirSelection()
        {
            string Link(string main, string sub, string p) => "<Link><MainReportFieldName>" + main + "</MainReportFieldName><SubreportFieldName>" + sub + "</SubreportFieldName><LinkedPName>" + p + "</LinkedPName></Link>";
            string Parameter(string name) => "<Field><Name>" + name + "</Name><Type>xsd:decimal</Type></Field>";
            var sub = new ReportPart("sub00", "lines", Areas(Area("Details", "Details", "", "", Section("SD", 200))),
                Def(parameters: Parameter("Pm-t.n") + Parameter("Pm-t.i") + Parameter("Pm-@f"), selection: "{s.n} = {?Pm-t.n} and {s.x} > 0"), Database(Table("s", "n:xsd:decimal", "i:xsd:long", "x:xsd:decimal")))
            {
                Links = Node("Links", Link("{t.n}", "{s.n}", "{?Pm-t.n}") + Link("{t.i}", "{s.i}", "{?Pm-t.i}") + Link("{@f}", "{s.x}", "{?Pm-@f}")),
            };
            Conversion c = Convert(Dump(Database(Table("t", "n:xsd:decimal", "i:xsd:long")), Def(),
                Areas(Area("Details", "Details", "", "", Section("D", 400, "", "", Object("SubreportObject", "S", "<SubreportName>lines</SubreportName>")))), null, "", sub));
            XElement r = Checked(c);
            Assert.Equal(new[] { "{t.n} Pm-t.n {s.n}", "{t.i} Pm-t.i -" }, All(r, "SubreportLink").Select(l => Attributes(l, "parentField", "parameter", "field")));
            Assert.Equal(new[] { "subreport link on a formula or summary" }, Items(c, LogLevel.Unsupported));
            Assert.Equal(new[] { "i", "n" }, All(r, "Table").First().Elements().Select(f => (string?)f.Attribute("name")));   // the link fields are declared
        }

        [Fact]
        public void ParametersNobodyUsesNeedNoValue()
        {
            string Parameter(string name, string type, string usage) => "<Field><Name>" + name + "</Name><Type>" + type + "</Type><Usage>" + usage + "</Usage></Field>";
            string parameters = Parameter("used", "xsd:string", "InUse, ShownOnPanel") + Parameter("text", "xsd:string", "NotInUse, ShownOnPanel, EditableOnPanel") + Parameter("number", "xsd:decimal", "NotInUse") + Parameter("date", "xsd:date", "NotInUse");
            var sub = new ReportPart("sub00", "s", Areas(Area("Report", "Footer", "", "", Section("SF", 200))), Def(parameters: parameters), Database(Table("s", "n:xsd:decimal"))) { Links = Node("Links", "<Link><MainReportFieldName>{t.n}</MainReportFieldName><SubreportFieldName/><LinkedPName>{?number}</LinkedPName></Link>") };
            XElement r = Checked(Convert(Dump(Database(Table("t", "n:xsd:decimal")), Def(parameters: parameters), Areas(Area("Details", "Details", "", "", Section("D", 400, "", "", Object("SubreportObject", "S", "<SubreportName>s</SubreportName>")))), null, "", sub)));
            XElement main = r.Element(Converter.Ns + "Parameters")!;
            Assert.Equal(new[] { "used string -", "text string ", "number number 0", "date date 2000-01-01" }, main.Elements().Select(p => Attributes(p, "name", "type", "default")));   // hosts count on the position
            Assert.Equal(new[] { "used", "number" }, All(r, "Subreport").Single().Element(Converter.Ns + "Parameters")!.Elements().Select(p => (string?)p.Attribute("name")));
        }

        [Fact]
        public void SubreportBorderConvertsOnlyWhenNotNone()
        {
            var sub = new ReportPart("sub00", "s", Areas(Area("Details", "Details", "", "", Section("SD", 200))), Def(), Database(Table("s", "n:xsd:decimal")));
            var sub2 = new ReportPart("sub01", "s2", Areas(Area("Details", "Details", "", "", Section("SD", 200))), Def(), Database(Table("s", "n:xsd:decimal")));
            string noBorder = Object("SubreportObject", "S1", "<SubreportName>s</SubreportName><Border><TopLineStyle>NoLine</TopLineStyle><RightLineStyle>NoLine</RightLineStyle><BottomLineStyle>NoLine</BottomLineStyle><LeftLineStyle>NoLine</LeftLineStyle></Border>");
            string bordered = Object("SubreportObject", "S2", "<SubreportName>s2</SubreportName><Border><TopLineStyle>Single</TopLineStyle><RightLineStyle>NoLine</RightLineStyle><BottomLineStyle>Double</BottomLineStyle><LeftLineStyle>Dash</LeftLineStyle><BorderColor>255</BorderColor></Border>");
            XElement r = Checked(Convert(Dump(Database(Table("t", "n:xsd:decimal")), Def(),
                Areas(Area("Details", "Details", "", "", Section("D", 400, "", "", noBorder + bordered))), null, "", sub, sub2)));
            XElement[] subs = All(r, "Subreport").ToArray();
            Assert.Equal("s - -", Attributes(subs[0], "name", "border", "borderColor"));
            Assert.Equal("s2 solid none double dash #FF0000", Attributes(subs[1], "name", "border", "borderColor"));
        }

        // ------------------------------------------------------------------ sort keys (spec Q38)

        private sealed class Keys : ITableKeys
        {
            private readonly Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> _keys = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["t"] = new[] { new[] { "id" }, new[] { "g", "n" } },
                ["c"] = new[] { new[] { "no" } },
                ["heap"] = new string[0][],
            };

            public IReadOnlyList<IReadOnlyList<string>>? UniqueKeys(string table) => _keys.TryGetValue(table, out IReadOnlyList<IReadOnlyList<string>>? k) ? k : null;
        }

        [Theory]
        [InlineData("t.id", null)]
        [InlineData("T.G t.N", null)]
        [InlineData("t.g", "sort keys not unique")]
        [InlineData("", "sort keys not unique")]
        public void SortKeysMustIdentifyTheRecord(string keys, string? warning)
        {
            // c is joined by its key, so its row follows from the row of t
            Conversion c = Convert(Dump(Database(Table("t", "id:xsd:long", "g:xsd:string", "n:xsd:decimal", "cno:xsd:long") + Table("c", "no:xsd:long"), Link("t", "c", "LeftOuterJoin", "cno=no")),
                Def(sorts: string.Concat(keys.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(k => Sort(k.Split('.')[0], k.Split('.')[1])))), Areas()), new ConversionOptions { Keys = new Keys() });
            Assert.Equal(warning == null ? new string[0] : new[] { warning }, Items(c, LogLevel.Warning));
        }

        [Fact]
        public void SortKeysFollowLinksInTheirDirection()
        {
            var t = new SortKeyTable("t", new[] { new[] { "id" } });
            var c = new SortKeyTable("c", new[] { new[] { "no" } });
            var outer = new SortKeyLink("t.cno", "c.no", inner: false);
            Assert.Equal(new[] { "t" }, SortKeys.Undetermined(new[] { t, c }, new[] { outer }, new[] { "c.no" }));
            Assert.Empty(SortKeys.Undetermined(new[] { t, c }, new[] { outer }, new[] { "t.id" }));
            // an inner join also works against its direction: t.id = c.ref
            Assert.Empty(SortKeys.Undetermined(new[] { t, c }, new[] { new SortKeyLink("t.id", "c.ref", inner: true) }, new[] { "c.no" }));
            Assert.Equal(new[] { "t" }, SortKeys.Undetermined(new[] { t, c }, new[] { new SortKeyLink("t.id", "c.ref", inner: false) }, new[] { "c.no" }));
        }

        [Fact]
        public void TablesWithoutKeysOrOutsideTheDatabaseAreReported()
        {
            Conversion c = Convert(Dump(Database(Table("heap", "x:xsd:long")), Def(sorts: Sort("heap", "x")), Areas()), new ConversionOptions { Keys = new Keys() });
            Assert.Equal(new[] { "sort keys not unique (a table has no unique key to judge by)" }, Items(c, LogLevel.Warning));
            c = Convert(Dump(Database(Table("gone", "x:xsd:long")), Def(), Areas()), new ConversionOptions { Keys = new Keys() });
            Assert.Equal(new[] { "sort keys not checked: table not in the database" }, Items(c, LogLevel.Warning));
        }
    }
}
