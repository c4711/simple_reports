using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Xunit;
using static SimpleReports.CrystalBridge.Tests.Ras;

namespace SimpleReports.CrystalBridge.Tests
{
    /// <summary>T-CB-03: formula text, formats, the repair of formulas that do not compile, pictures, snapshots, inventory.</summary>
    public sealed class ToolTests
    {
        // ------------------------------------------------------------------ formula text

        [Theory]
        [InlineData(null, true)]
        [InlineData("  ", true)]
        [InlineData("// a\n  // b", true)]
        [InlineData("// a\nTrue", false)]
        [InlineData("\"// text\"", false)]
        public void CommentsAloneAreNoFormula(string? text, bool blank) => Assert.Equal(blank, FormulaText.IsBlank(text));

        [Fact]
        public void ReferencesOutsideCommentsAndStrings() =>
            Assert.Equal(new[] { "t.a", "@f", "?p", "#r" }, FormulaText.References("{t.a} + {@f} // {t.x}\r\n & \"{t.y} \"\"{t.z}\" + {?p} & '{t.w}' + {#r}"));

        [Theory]
        [InlineData("Sum ({t.n}, {t.d}, \"daily\") / 2", "Sum ({t.n}, {t.d}) / 2")]
        [InlineData("GroupName ({t.d}, \"daily\")", "GroupName ({t.d})")]
        [InlineData("Sum ({t.n}, {t.d}, \"monthly\")", "Sum ({t.n}, {t.d}, \"monthly\")")]
        [InlineData("ToText({t.n}, 0, \"daily\")", "ToText({t.n}, 0, \"daily\")")]
        [InlineData("Round(Sum({t.n}, {t.d}, 'daily'), 2)", "Round(Sum({t.n}, {t.d}), 2)")]
        public void DailyConditionsOfDateGroups(string formula, string expected) => Assert.Equal(expected, FormulaText.DropDaily(formula));

        [Fact]
        public void ColorConstantsOnlyOutsideStringsAndComments() =>
            Assert.Equal("if {t.crRed} = \"crRed\" then \"#FF0000\" // crBlue", FormulaText.ColorFormula("if {t.crRed} = \"crRed\" then crred // crBlue"));

        [Theory]
        [InlineData("{s.a} = {?Pm-t.a}", true)]
        [InlineData("{?pm-t.a} = {S.A} and {s.b} > 1", true)]
        [InlineData("({s.a} = {?Pm-t.a}) and {s.b} > 1", true)]
        [InlineData("{s.a} = {?Pm-t.a} or {s.b} > 1", false)]
        [InlineData("not ({s.a} = {?Pm-t.a})", false)]
        [InlineData("{s.a} >= {?Pm-t.a}", false)]
        [InlineData("{s.a} = {?Pm-t.a} + 1", false)]
        [InlineData("// {s.a} = {?Pm-t.a}", false)]
        public void LinkConjuncts(string selection, bool expected) => Assert.Equal(expected, FormulaText.HasLinkConjunct(selection, "{s.a}", "{?Pm-t.a}"));

        // ------------------------------------------------------------------ formats

        private static string? Format(string type, string format) => FormatMapping.Of(Node("FieldFormat", format), type, new ConversionLog(), "x");

        private static string Number(string rest) => "<CommonFormat><UseSystemDefault>false</UseSystemDefault></CommonFormat><NumericFormat>" + rest + "</NumericFormat>";

        [Theory]
        [InlineData("<NDecimalPlaces>2</NDecimalPlaces><UseLeadZero>true</UseLeadZero><ThousandsSeparator>true</ThousandsSeparator>", "#,##0.00")]
        [InlineData("<NDecimalPlaces>0</NDecimalPlaces><UseLeadZero>false</UseLeadZero>", "0")]
        [InlineData("<NDecimalPlaces>1</NDecimalPlaces><UseLeadZero>false</UseLeadZero>", "#.0")]
        [InlineData("<NDecimalPlaces>2</NDecimalPlaces><UseLeadZero>true</UseLeadZero><NegativeFormat>NotNegative</NegativeFormat>", "0.00;0.00")]
        [InlineData("<NDecimalPlaces>2</NDecimalPlaces><UseLeadZero>true</UseLeadZero><NegativeFormat>Bracketed</NegativeFormat><SuppressIfZero>true</SuppressIfZero>", "0.00;(0.00);\"\"")]
        [InlineData("<NDecimalPlaces>0</NDecimalPlaces><UseLeadZero>true</UseLeadZero><NegativeFormat>LeadingMinus</NegativeFormat><SuppressIfZero>true</SuppressIfZero>", "0;-0;\"\"")]
        public void NumberFormats(string ras, string expected) => Assert.Equal(expected, Format("xsd:decimal", Number(ras)));

        [Fact]
        public void DateAndTimeFormats()
        {
            const string common = "<CommonFormat><UseSystemDefault>false</UseSystemDefault></CommonFormat>";
            string Date(string rest) => common + "<DateFormat>" + rest + "<DateFirstSeparator>.</DateFirstSeparator><DateSecondSeparator>.</DateSecondSeparator></DateFormat>";
            const string time = "<TimeFormat><TimeBase>24Hour</TimeBase><HourFormat>NumericHour</HourFormat><MinuteFormat>NumericMinute</MinuteFormat><SecondFormat>NoSecond</SecondFormat><HourMinuteSeparator>:</HourMinuteSeparator></TimeFormat>";
            Assert.Equal("dd.MM.yyyy", Format("xsd:date", Date("<SystemDefaultType>ShortDate</SystemDefaultType><YearFormat>LongYear</YearFormat>")));
            Assert.Equal("dd.MM.yy", Format("xsd:date", Date("<YearFormat>ShortYear</YearFormat><MonthFormat>LeadingZeroNumericMonth</MonthFormat><DayFormat>LeadingZeroNumericDay</DayFormat><DateOrder>DayMonthYear</DateOrder>")));
            Assert.Equal("MMMM.yyyy", Format("xsd:date", Date("<YearFormat>LongYear</YearFormat><MonthFormat>LongMonth</MonthFormat><DayFormat>NoDay</DayFormat><DateOrder>DayMonthYear</DateOrder>")));
            Assert.Equal("HH:mm", Format("xsd:time", common + time));
            Assert.Equal("dd.MM.yyyy", Format("xsd:dateTime", common + "<DateFormat><SystemDefaultType>ShortDate</SystemDefaultType></DateFormat>" + time + "<DateTimeFormat><DateTimeOrder>DateOnly</DateTimeOrder></DateTimeFormat>"));
            Assert.Equal("dd.MM.yyyy HH:mm", Format("xsd:dateTime", common + "<DateFormat><SystemDefaultType>ShortDate</SystemDefaultType></DateFormat>" + time + "<DateTimeFormat><DateTimeOrder>DateThenTime</DateTimeOrder><DateTimeSeparator> </DateTimeSeparator></DateTimeFormat>"));
            // WP15-2: UseSystemDefault=true still honors DateTimeOrder (e.g. DateOnly / TimeOnly)
            const string sys = "<CommonFormat><UseSystemDefault>true</UseSystemDefault></CommonFormat>";
            Assert.Equal("dd.MM.yyyy  HH:mm:ss", Format("xsd:dateTime", sys));
            Assert.Equal("dd.MM.yyyy", Format("xsd:dateTime", sys + "<DateTimeFormat><DateTimeOrder>DateOnly</DateTimeOrder></DateTimeFormat>"));
            Assert.Equal("HH:mm:ss", Format("xsd:dateTime", sys + "<DateTimeFormat><DateTimeOrder>TimeOnly</DateTimeOrder></DateTimeFormat>"));
            // WP15.2-2: UseSystemDefault=true still honors NumericFormat/SuppressIfZero
            Assert.Equal("#,##0.00;-#,##0.00;\"\"", Format("xsd:decimal", sys + "<NumericFormat><SuppressIfZero>true</SuppressIfZero></NumericFormat>"));
            Assert.Equal("#,##0;-#,##0;\"\"", Format("xsd:int", sys + "<NumericFormat><SuppressIfZero>true</SuppressIfZero></NumericFormat>"));
        }

        // ------------------------------------------------------------------ formulas that do not compile

        private static ReportDump WithFormulas(string formulas, string section = "", string selection = "") =>
            Dump(Database(Table("t", "g:xsd:string", "n:xsd:decimal")), Def(formulas, selection: selection),
                Areas(Area("Details", "Details", "", "", Section("D", 400, "", section, FieldObject("F", "{@used}", "xsd:decimal")))));

        [Fact]
        public void UntranslatedFormulasAreKeptVerbatim()
        {
            const string text = "WhilePrintingRecords;\nNumberVar x := 1";
            Conversion c = Convert(WithFormulas(Formula("used", "xsd:decimal", "{@inner} + 1") + Formula("inner", "xsd:decimal", text)));
            XElement r = Checked(c);
            XElement inner = All(r, "Formula").Single(f => (string?)f.Attribute("name") == "inner");
            Assert.Equal("untranslated", (string?)inner.Attribute("status"));
            Assert.Equal(text, inner.Value.Replace("\r\n", "\n"));
            Assert.Equal(new[] { "SR2201" }, c.Log.Validation.Where(d => d.Severity == SimpleReports.Diagnostics.DiagnosticSeverity.Error).Select(d => d.Code));
            Assert.Single(Items(c, LogLevel.Untranslated));
        }

        [Fact]
        public void OtherFormulasMoveIntoANamedOne()
        {
            Conversion c = Convert(WithFormulas(Formula("used", "xsd:decimal", "1"), Conditions("EnableSuppress", "Fancy({t.n})", "BackgroundColor", "Color(1, 2, 3)"), selection: "{t.n} = Fancy(2)"));
            XElement r = Checked(c);
            Assert.Equal(new[] { "boolean Fancy({t.n})", "string Color(1, 2, 3)", "boolean {t.n} = Fancy(2)" },
                All(r, "Formula").Where(f => f.Attribute("status") != null).Select(f => Attributes(f, "type") + " " + f.Value).OrderBy(x => x.Length).ThenBy(x => x, StringComparer.Ordinal));
            Assert.All(All(r, "Conditional"), x => Assert.StartsWith("{@untranslated_", x.Value, StringComparison.Ordinal));
            Assert.StartsWith("{@untranslated_", All(r, "RecordSelection").Single().Value, StringComparison.Ordinal);
            Assert.Equal(3, Items(c, LogLevel.Untranslated).Length);
        }

        [Fact]
        public void UnusedFormulasThatDoNotCompileAreLeftOut()
        {
            Conversion c = Convert(WithFormulas(Formula("used", "xsd:decimal", "1") + Formula("dead", "unknown", "{t.gone} + 1", 0) + Formula("deader", "unknown", "{@dead} * 2", 0) + Formula("fine", "unknown", "{t.n} * 2", 0)));
            XElement r = Checked(c);
            Assert.Equal(new[] { "used", "fine" }, All(r, "Formula").Select(f => (string?)f.Attribute("name")));
            Assert.Equal(2, Items(c, LogLevel.Approximated).Length);
            Assert.True(c.Log.Validation.All(d => d.Severity != SimpleReports.Diagnostics.DiagnosticSeverity.Error));
        }

        [Fact]
        public void TypesCrystalDoesNotKnowAreInferred()
        {
            Conversion c = Convert(WithFormulas(Formula("used", "xsd:decimal", "1") + Formula("a", "unknown", "{t.n} * 2") + Formula("b", "unknown", "{t.n} > 1") + Formula("c", "unknown", "CurrentDate") + Formula("d", "unknown", "")));
            Assert.Equal(new[] { "used number", "a number", "b boolean", "c date", "d string" }, All(Checked(c), "Formula").Select(f => Attributes(f, "name", "type")));
            Assert.Empty(Items(c, LogLevel.Untranslated));
        }

        // ------------------------------------------------------------------ pictures

        [Fact]
        public void PicturesMatchByPlaceAndSize()
        {
            PlacedImage Image(int page, double x, double y, double w, double h) => new PlacedImage(page, x, y, w, h, new[] { (byte)page, (byte)x, (byte)y }, ".png");
            var logo = new PictureSlot("main/Logo", 350, 218, 80);
            var small = new PictureSlot("main/Small", 60, 50, 20);
            var same = new PictureSlot("main/Same", 60, 50, 20);
            var missing = new PictureSlot("main/Missing", 60, 10, 10);
            PlacedImage a = Image(1, 60.4, 30, 50, 20), b = Image(1, 60, 400, 50.3, 20), l = Image(1, 350.2, 10, 218.4, 80.4), again = Image(2, 350.2, 10, 218.4, 80.4);
            IReadOnlyDictionary<string, PlacedImage> m = PictureMatcher.Match(new[] { logo, small, same, missing }, new[] { again, b, a, l });
            Assert.Same(l, m["main/Logo"]);
            Assert.Same(a, m["main/Small"]);   // the same size in print order
            Assert.Same(b, m["main/Same"]);
            Assert.False(m.ContainsKey("main/Missing"));
        }

        [Fact]
        public void PictureSlotsAreInPrintOrder()
        {
            var sub = new ReportPart("sub00", "s", Areas(Area("Details", "Details", "", "", Section("SD", 200, "", "", Object("PictureObject", "InSub", "", left: 20)))), Def(), Database(""));
            ReportDump dump = Dump(Database(""), Def(), Areas(
                Area("Page", "Footer", "", "", Section("PF", 200, "", "", Object("PictureObject", "Foot", "", left: 100, width: 400, height: 200))),
                Area("Report", "Footer", "", "", Section("RF", 200, "", "", Object("SubreportObject", "S", "<SubreportName>s</SubreportName>", left: 40)))), null, "", sub);
            Assert.Equal(new[] { "sub00/InSub 31.35", "main/Foot 33.35" }, PictureMatcher.Slots(dump).Select(s => s.Key + " " + s.X.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
        }

        // ------------------------------------------------------------------ snapshots

        [Fact]
        public void SnapshotsKeepTypesAndValues()
        {
            var set = new DataSet("main");
            DataTable t = set.Tables.Add("t");
            t.Columns.Add("s", typeof(string));
            t.Columns.Add("d", typeof(double));
            t.Columns.Add("m", typeof(decimal));
            t.Columns.Add("i", typeof(int));
            t.Columns.Add("k", typeof(short));
            t.Columns.Add("dt", typeof(DateTime));
            t.Columns.Add("b", typeof(bool));
            t.Rows.Add("Straße \"x\"\n", 0.1 + 0.2, 1234.50m, 42, (short)-7, new DateTime(2026, 3, 1, 13, 5, 9), true);
            t.Rows.Add(DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);
            string json = TableSnapshot.Write(new[] { new KeyValuePair<string, DataSet>(TableSnapshot.Main, set), new KeyValuePair<string, DataSet>("sub", new DataSet("sub")) });
            Dictionary<string, DataSet> read = TableSnapshot.Read(json);
            Assert.Equal(new[] { "main", "sub" }, read.Keys);
            DataTable copy = read["MAIN"].Tables["t"]!;
            Assert.Equal(t.Columns.Cast<DataColumn>().Select(c => c.DataType), copy.Columns.Cast<DataColumn>().Select(c => c.DataType));
            Assert.Equal(t.Rows[0].ItemArray, copy.Rows[0].ItemArray);
            Assert.All(copy.Rows[1].ItemArray, v => Assert.Equal(DBNull.Value, v));
            Assert.Equal(json, TableSnapshot.Write(read));
        }

        // ------------------------------------------------------------------ conformance files

        private static string Conformance
        {
            get
            {
                string? dir = AppContext.BaseDirectory;
                while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
                return Path.Combine(dir!, "tests", "conformance");
            }
        }

        [Fact]
        public void WritingTheConformanceSuiteKeepsItsNotation()
        {
            string[] files = Directory.GetFiles(Conformance, "*.cases.json");
            Assert.NotEmpty(files);
            foreach (string file in files)
            {
                string text = File.ReadAllText(file, Encoding.UTF8).Replace("\r\n", "\n");
                Assert.Equal(text.TrimEnd('\n'), ConformanceFile.Parse(text).ToJson().TrimEnd('\n'));
            }
        }

        [Fact]
        public void ExpectedTextsPerRun()
        {
            ConformanceFile f = ConformanceFile.Parse("{\"runs\":[\"base\",\"enus\"],\"cases\":[{\"id\":\"a\",\"type\":\"number\",\"formula\":\"1\",\"expected\":{\"base\":\"1,00\",\"enus\":\"1.00\"},\"skip\":{\"enus\":\"why\"}},{\"id\":\"b\",\"type\":\"number\",\"formula\":\"x\"}]}");
            Assert.True(f.IsSkipped("a", "enus"));
            Assert.True(f.Matches("a", "base", "1,00"));
            Assert.False(f.Matches("a", "enus", "1,00"));
            Assert.Null(f.Expected("b", "base"));
            f.SetExpected("b", new Dictionary<string, string> { ["base"] = "#ERROR one", ["enus"] = "#ERROR one" });
            Assert.True(f.Matches("b", "enus", "#ERROR another text"));
            f.SetExpected("b", new Dictionary<string, string> { ["base"] = "x", ["enus"] = "y" });
            Assert.Equal("y", ConformanceFile.Parse(f.ToJson()).Expected("b", "enus"));
        }

        [Fact]
        public void TheRecordHasTheColumnTypesOfTheHarness()
        {
            ConformanceRecord record = ConformanceRecord.Parse(File.ReadAllText(Path.Combine(Conformance, "record.json"), Encoding.UTF8));
            string TypeOf(string column) => record.Table.Columns[column]!.DataType.Name;
            Assert.Equal("Double Decimal Int32 Int16 String DateTime Boolean", string.Join(" ", new[] { "n1", "c1", "i1", "i2", "s1", "d1", "b1" }.Select(TypeOf)));
            Assert.Equal(1234.5m, record.Table.Rows[0]["c1"]);
            Assert.Equal(DBNull.Value, record.Table.Rows[0]["nn"]);
            Assert.Equal("en-US", record.Runs["enus"].Culture);
        }

        // ------------------------------------------------------------------ inventory, log

        [Fact]
        public void InventoryCountsReportsAndOccurrences()
        {
            var inventory = new Inventory();
            ReportDump Report() => Dump(Database(Table("a", "x:xsd:long") + Table("b", "x:xsd:long"), Link("a", "b", "LeftOuterJoin", "x=x")),
                Def(Formula("f", "xsd:string", "ToText({a.x}) // Mid(1)") + Formula("g", "xsd:string", "ToText({a.x}) & Left(\"Right(\", 1)"), groups: Group("a", "x"), selection: "{a.x} > 1"),
                Areas(Area("Details", "Details", "Hide", "", Section("Da", 100, "SuppressIfBlank", Conditions("EnableSuppress", "{a.x} = 1")), Section("Db", 100, "", "", FieldObject("P", "PageNofM", "xsd:string"))),
                    Area("Report", "Footer", "", "", Section("RF", 100))));
            inventory.Add(Report(), "one");
            inventory.Add(Report(), "two");
            Assert.Equal(2, inventory.Reports);
            Assert.Equal("2/4", inventory.ReportsWith("function: totext") + "/" + inventory.OccurrencesOf("function: totext"));
            Assert.Equal(0, inventory.ReportsWith("function: mid") + inventory.ReportsWith("function: right"));
            Assert.Equal(2, inventory.ReportsWith("data: link LeftOuterJoin"));
            Assert.Equal(2, inventory.ReportsWith("several sections: Details"));
            Assert.Equal(2, inventory.ReportsWith("conditional section: EnableSuppress"));
            Assert.Equal(2, inventory.ReportsWith("special field: PageNofM"));
            Assert.Equal(2, inventory.ReportsWith("record selection"));
            Assert.Contains("several sections: Details\t2\t2\n", inventory.ToText());
        }

        [Fact]
        public void TheLogListsItemsOnce()
        {
            var log = new ConversionLog();
            log.Add(LogLevel.Approximated, "main", "x", "Größe <1>");
            log.Add(LogLevel.Approximated, "main", "x", "Größe <1>");
            log.Count("object Text");
            string json = log.ToJson("r");
            Assert.Single(log.Items);
            Assert.Contains("\"detail\": \"Größe <1>\"", json);
            Assert.Contains("\"object Text\": 1", json);
        }
    }
}
