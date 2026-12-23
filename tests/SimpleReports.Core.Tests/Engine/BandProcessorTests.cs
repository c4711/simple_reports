using System.Collections.Generic;
using System.Linq;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using Xunit;
using static SimpleReports.Core.Tests.Engine.EngineKit;

namespace SimpleReports.Core.Tests.Engine
{
    /// <summary>
    /// The band processor (architecture §8.1, WP7): the section instance stream, conditional section properties,
    /// <c>Previous</c>/<c>Next</c> (T-FX-PN), running totals (T-DATA-05) and the section order on pages (T-LAY-01/02).
    /// </summary>
    public sealed class BandProcessorTests
    {
        private static string Kinds(IEnumerable<SectionInstance> bands) =>
            string.Join(" ", bands.Select(b => b.Section.Name + (b.Row >= 0 ? b.Row.ToString(System.Globalization.CultureInfo.InvariantCulture) : "")));

        // ------------------------------------------------------------------ stream

        [Fact]
        public void SectionsComeInPrintOrderWithNestedGroupsAndSubsections()
        {
            string xml = Report(@"<Groups><Group name=""C"" on=""{o.cust}""/><Group name=""Big"" on=""{o.amount} > 6""/></Groups>", @"
    <ReportHeader name=""RH"" height=""12""/>
    <PageHeader name=""PH"" height=""12""/>
    <GroupHeader name=""HC"" group=""C"" height=""12""/>
    <GroupHeader name=""HB"" group=""Big"" height=""12""/>
    <Details name=""Da"" height=""12""/>
    <Details name=""Db"" height=""12""/>
    <GroupFooter name=""FB"" group=""Big"" height=""12""/>
    <GroupFooter name=""FC"" group=""C"" height=""12""/>
    <ReportFooter name=""RF"" height=""12""/>
    <PageFooter name=""PF"" height=""12""/>");
            Run(xml, new Provider(Orders), out List<SectionInstance> bands);

            // Page header and footer of a main report are not in the stream: the paginator adds them on every page.
            Assert.Equal("RH0 HC0 HB0 Da0 Db0 Da1 Db1 FB1 FC1 HC2 HB2 Da2 Db2 FB2 HB3 Da3 Db3 FB3 FC3 HC4 HB4 Da4 Db4 FB4 FC4 RF4", Kinds(bands));

            // The first header subsection of a group instance knows where the instance ends (keep group together, AD31).
            SectionInstance hc = bands.First(b => b.Section.Name == "HC" && b.Row == 2);
            Assert.True(hc.FirstOfGroup);
            Assert.Equal("FC", bands[hc.GroupEnd].Section.Name);
            Assert.Equal(3, bands[hc.GroupEnd].Row);
        }

        [Fact]
        public void AnEmptyReportPrintsEachSectionOnceWithoutARecord()
        {
            string xml = Report(@"<Groups><Group name=""C"" on=""{o.cust}""/></Groups>", @"
    <ReportHeader name=""RH"" height=""12""/><GroupHeader name=""HC"" group=""C"" height=""12""/><Details name=""D"" height=""12""/>
    <GroupFooter name=""FC"" group=""C"" height=""12""/><ReportFooter name=""RF"" height=""12"">" + Field("n", "Count({o.id})") + @"</ReportFooter>");
            Run(xml, new SimpleReports.Data.InMemoryDataProvider(SimpleReports.Data.RowSource.FromCsv("o.id,o.cust,o.amount\n")), out List<SectionInstance> bands);
            Assert.Equal("RH HC D FC RF", Kinds(bands));   // as Crystal (WP32, em_main_*)
            Assert.All(bands, b => Assert.Equal(-1, b.Row));
        }

        [Fact]
        public void PageIndependentPropertiesAreResolvedAndPageNumbersAreLeftToThePaginator()
        {
            string xml = Report("", @"
    <Details name=""Da"" height=""12"">
      <Conditional property=""suppress"">{o.id} mod 2 = 0</Conditional>
      <Conditional property=""newPageAfter"">PageNumber = 1</Conditional>
      <Conditional property=""keepTogether"">{o.cust} = 'B'</Conditional>
    </Details>
    <Details name=""Db"" height=""12"" newPageBefore=""true""/>");
            Run(xml, new Provider(Orders), out List<SectionInstance> bands);

            List<SectionInstance> a = bands.Where(b => b.Section.Name == "Da").ToList();
            Assert.Equal(new bool?[] { false, true, false, true, false }, a.Select(b => b.Resolved(SectionFlag.Suppress)));
            Assert.Equal(new bool?[] { false, false, true, true, false }, a.Select(b => b.Resolved(SectionFlag.KeepTogether)));
            Assert.All(a, b => Assert.Null(b.Resolved(SectionFlag.NewPageAfter)));          // depends on the page
            Assert.All(a, b => Assert.False(b.Resolved(SectionFlag.PrintAtBottomOfPage)));   // design value, no formula
            Assert.All(bands.Where(b => b.Section.Name == "Db"), b => Assert.True(b.Resolved(SectionFlag.NewPageBefore)));
        }

        // ------------------------------------------------------------------ T-LAY-01, T-LAY-02 (Page Model level)

        [Fact]
        public void SectionOrderAndRepetitionOnPages()
        {
            // 5 orders, 3 customers; a page body holds 6 lines of 12 pt between page header and footer.
            string xml = Report(@"<Groups><Group name=""C"" on=""{o.cust}""/></Groups>", @"
    <ReportHeader name=""RH"" height=""12"">" + Field("rh", "'RH'") + @"</ReportHeader>
    <PageHeader name=""PH"" height=""12"">
      <Conditional property=""suppress"">PageNumber = 1</Conditional>" + Field("ph", "'PH ' & ToText(PageNumber, 0)") + @"
    </PageHeader>
    <GroupHeader name=""HC"" group=""C"" height=""12"">" + Field("hc", "'H ' & {o.cust}") + @"</GroupHeader>
    <Details name=""D"" height=""12"">" + Field("d", "ToText({o.id}, 0)") + @"</Details>
    <GroupFooter name=""FC"" group=""C"" height=""12"">" + Field("fc", "'F ' & {o.cust}") + @"</GroupFooter>
    <ReportFooter name=""RF"" height=""12"">" + Field("rf", "'RF'") + @"</ReportFooter>
    <PageFooter name=""PF"" height=""12"">" + Field("pf", "'PF ' & ToText(PageNumber, 0)") + @"</PageFooter>",
                @"<Page width=""300"" height=""136"" margins=""20 20 20 20""/>");
            PageModelDocument model = Render(xml, new Provider(Orders));

            // Page 1: the suppressed page header takes no space, so 7 sections fit; the page footer comes last.
            Assert.Equal(2, model.Pages.Count);
            Assert.Equal(new[] { "RH", "H A", "1", "2", "F A", "H B", "3", "PF 1" }, Texts(model, 1));
            Assert.Equal(new[] { "PH 2", "4", "F B", "H C", "5", "F C", "RF", "PF 2" }, Texts(model, 2));

            // Consecutive sections are stacked from the top margin; the page footer sits at the bottom of the page.
            Assert.Equal(Text(model, 1, "RH").Baseline + 12, Text(model, 1, "H A").Baseline, 3);
            Assert.Equal(136 - 20 - 12, Text(model, 1, "PF 1").Baseline - (Text(model, 1, "RH").Baseline - 20), 3);
        }

        [Fact]
        public void SubsectionsAreSuppressedEachOnItsOwn()
        {
            string xml = Report("", @"
    <Details name=""Da"" height=""12""><Conditional property=""suppress"">{o.id} mod 2 = 0</Conditional>" + Field("a", "'a' & ToText({o.id}, 0)") + @"</Details>
    <Details name=""Db"" height=""12""><Conditional property=""suppress"">{o.id} mod 2 = 1</Conditional>" + Field("b", "'b' & ToText({o.id}, 0)") + @"</Details>
    <Details name=""Dc"" height=""12"">" + Field("c", "'c' & ToText({o.id}, 0)", inner: @"<Conditional property=""suppress"">{o.id} = 3</Conditional>") + @"</Details>
    <Details name=""Dd"" height=""12"" suppressBlank=""true"">" + Field("d", "'d' & ToText({o.id}, 0)", inner: @"<Conditional property=""suppress"">{o.id} &lt;&gt; 4</Conditional>") + @"</Details>");
            PageModelDocument model = Render(xml, new Provider(Orders));

            Assert.Equal(new[] { "a1", "c1", "b2", "c2", "a3", "b4", "c4", "d4", "a5", "c5" }, Texts(model, 1));
            // A suppressed element keeps its section's height; a blank section with suppressBlank takes no space.
            double pitch = Text(model, 1, "c2").Baseline - Text(model, 1, "b2").Baseline;
            Assert.Equal(12, pitch, 3);
            Assert.Equal(24, Text(model, 1, "a3").Baseline - Text(model, 1, "b2").Baseline, 3);
            Assert.Equal(24, Text(model, 1, "b4").Baseline - Text(model, 1, "a3").Baseline, 3);   // c3's element is suppressed, its section stays
            Assert.Equal(12, Text(model, 1, "a5").Baseline - Text(model, 1, "d4").Baseline, 3);
            Assert.Equal(12, Text(model, 1, "b2").Baseline - Text(model, 1, "c1").Baseline, 3);   // d1 is blank and suppressed
        }

        [Fact]
        public void PageDependentSectionPropertiesAreEvaluatedOnTheirPage()
        {
            string xml = Report("", @"
    <Details name=""D"" height=""12"">
      <Conditional property=""newPageAfter"">PageNumber = 1 and {o.id} = 2</Conditional>
      <Conditional property=""suppress"">PageNumber = 2 and {o.id} = 4</Conditional>" + Field("d", "ToText({o.id}, 0)") + @"
    </Details>");
            PageModelDocument model = Render(xml, new Provider(Orders));
            Assert.Equal(new[] { "1", "2" }, Texts(model, 1));
            Assert.Equal(new[] { "3", "5" }, Texts(model, 2));
        }

        // ------------------------------------------------------------------ T-FX-PN

        [Fact]
        public void PreviousAndNextSeeTheNeighboursAcrossGroupsAndNullAtTheEdges()
        {
            string fields = Field("prev", "Previous({o.id})") + Field("next", "Next({o.id})", x: 60)
                + Field("pn", "PreviousIsNull({o.id})", x: 120) + Field("nn", "NextIsNull({o.id})", x: 180)
                + Field("first", "OnFirstRecord", x: 240) + Field("last", "OnLastRecord", x: 300) + Field("rec", "RecordNumber", x: 360);
            string xml = Report(@"<Groups><Group name=""C"" on=""{o.cust}""/></Groups>", @"
    <GroupHeader name=""HC"" group=""C"" height=""12"">" + Field("hprev", "Previous({o.cust})") + Field("hnext", "Next({o.cust})", x: 60) + @"</GroupHeader>
    <Details name=""D"" height=""12"">" + fields + @"</Details>
    <ReportFooter name=""RF"" height=""12"">" + Field("fnext", "Next({o.id})") + @"</ReportFooter>");
            Run(xml, new Provider(Orders), out List<SectionInstance> bands);

            Assert.Equal(new[] { "null", "1,00", "2,00", "3,00", "4,00" }, Values(bands, "prev"));
            Assert.Equal(new[] { "2,00", "3,00", "4,00", "5,00", "null" }, Values(bands, "next"));
            Assert.Equal(new[] { "Wahr", "Falsch", "Falsch", "Falsch", "Falsch" }, Values(bands, "pn"));
            Assert.Equal(new[] { "Falsch", "Falsch", "Falsch", "Falsch", "Wahr" }, Values(bands, "nn"));
            Assert.Equal(new[] { "Wahr", "Falsch", "Falsch", "Falsch", "Falsch" }, Values(bands, "first"));
            Assert.Equal(new[] { "Falsch", "Falsch", "Falsch", "Falsch", "Wahr" }, Values(bands, "last"));
            Assert.Equal(new[] { "1,00", "2,00", "3,00", "4,00", "5,00" }, Values(bands, "rec"));

            // A group header sees the record before its group (the last of the previous group), not a null.
            Assert.Equal(new[] { "null", "A", "B" }, Values(bands, "hprev"));
            Assert.Equal(new[] { "A", "B", "null" }, Values(bands, "hnext"));
            // The report footer is evaluated on the last record.
            Assert.Equal(new[] { "null" }, Values(bands, "fnext"));
        }

        // ------------------------------------------------------------------ T-DATA-05

        [Fact]
        public void RunningTotalsEvaluateAndResetAsDeclared()
        {
            string head = @"<Groups><Group name=""C"" on=""{o.cust}""/></Groups>
  <RunningTotals>
    <RunningTotal name=""sum"" fn=""sum"" of=""{o.amount}""/>
    <RunningTotal name=""cnt"" fn=""count"" of=""{o.id}""/>
    <RunningTotal name=""max"" fn=""maximum"" of=""{o.amount}""/>
    <RunningTotal name=""min"" fn=""minimum"" of=""{o.amount}""/>
    <RunningTotal name=""avg"" fn=""average"" of=""{o.amount}""/>
    <RunningTotal name=""perCust"" fn=""sum"" of=""{o.amount}"" reset=""group"" resetGroup=""C""/>
    <RunningTotal name=""onChange"" fn=""count"" of=""{o.id}"" reset=""change"" resetOn=""{o.cust}""/>
    <RunningTotal name=""odd"" fn=""sum"" of=""{o.amount}"" evaluate=""formula"" evaluateFormula=""{o.id} mod 2 = 1""/>
    <RunningTotal name=""custs"" fn=""count"" of=""{o.cust}"" evaluate=""change"" evaluateOn=""{o.cust}""/>
    <RunningTotal name=""groups"" fn=""count"" of=""{o.cust}"" evaluate=""group"" evaluateGroup=""C""/>
    <RunningTotal name=""resetBig"" fn=""sum"" of=""{o.amount}"" reset=""formula"" resetFormula=""{o.amount} &gt; 15""/>
  </RunningTotals>";
            string[] names = { "sum", "cnt", "max", "min", "avg", "perCust", "onChange", "odd", "custs", "groups", "resetBig" };
            string details = string.Concat(names.Select((n, i) => Field(n, "{#" + n + "}", x: i * 40, w: 40, extra: "format=\"0.##\"")));
            string xml = Report(head, @"<GroupHeader name=""HC"" group=""C"" height=""12"">" + Field("hsum", "{#perCust}", extra: "format=\"0.##\"") + @"</GroupHeader>
    <Details name=""D"" height=""12"">" + details + @"</Details>
    <GroupFooter name=""FC"" group=""C"" height=""12"">" + Field("fsum", "{#perCust}", extra: "format=\"0.##\"") + @"</GroupFooter>");
            Run(xml, new Provider(Orders), out List<SectionInstance> bands);

            // amounts in print order: A 10, 20 | B 5, 7 | C 1
            Assert.Equal(new[] { "10", "30", "35", "42", "43" }, Values(bands, "sum"));
            Assert.Equal(new[] { "1", "2", "3", "4", "5" }, Values(bands, "cnt"));
            Assert.Equal(new[] { "10", "20", "20", "20", "20" }, Values(bands, "max"));
            Assert.Equal(new[] { "10", "10", "5", "5", "1" }, Values(bands, "min"));
            Assert.Equal(new[] { "10", "15", "11,67", "10,5", "8,6" }, Values(bands, "avg"));
            Assert.Equal(new[] { "10", "30", "5", "12", "1" }, Values(bands, "perCust"));
            Assert.Equal(new[] { "1", "2", "1", "2", "1" }, Values(bands, "onChange"));
            Assert.Equal(new[] { "10", "10", "15", "15", "16" }, Values(bands, "odd"));
            Assert.Equal(new[] { "1", "1", "2", "2", "3" }, Values(bands, "custs"));
            Assert.Equal(new[] { "1", "1", "2", "2", "3" }, Values(bands, "groups"));
            Assert.Equal(new[] { "10", "20", "25", "32", "33" }, Values(bands, "resetBig"));

            // In print order: a group header shows the value after its first record, a group footer after its last.
            Assert.Equal(new[] { "10", "5", "1" }, Values(bands, "hsum"));
            Assert.Equal(new[] { "30", "12", "1" }, Values(bands, "fsum"));
        }

        // ------------------------------------------------------------------ conditional element properties

        [Fact]
        public void ConditionalColorBoldAndItalicChangeTheText()
        {
            string field = Field("d", "ToText({o.id}, 0)", inner: @"
        <Conditional property=""color"">if {o.id} = 2 then '#ff0000' else ''</Conditional>
        <Conditional property=""bold"">{o.id} = 3</Conditional>
        <Conditional property=""italic"">{o.id} = 3</Conditional>");
            string line = @"<Line x1=""0"" y1=""11"" x2=""50"" y2=""11"" width=""0.5"" color=""#000000""><Conditional property=""color"">IIf({o.id} = 4, '#00FF00', '#000000')</Conditional></Line>";
            string xml = Report("", @"<Details name=""D"" height=""12"">" + field + line + "</Details>");
            RenderResult result = TryRender(xml, new Provider(Orders));
            Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
            Assert.DoesNotContain(result.Diagnostics, d => d.Code == DiagnosticCodes.NotSupportedYet);
            PageModelDocument model = result.PageModel!;

            // An empty string is no color: the design color stays.
            Assert.Equal(new[] { "#000000", "#FF0000", "#000000", "#000000", "#000000" }, model.Pages[0].Items.OfType<TextItem>().Select(t => t.Color));
            string boldItalic = Text(model, 1, "3").Font;
            FontEntry font = model.Fonts.Single(f => f.Id == boldItalic);
            Assert.True(font.Bold && font.Italic);
            Assert.All(new[] { "1", "2", "4", "5" }, t => Assert.NotEqual(boldItalic, Text(model, 1, t).Font));
            Assert.Equal(new[] { "#000000", "#000000", "#000000", "#00FF00", "#000000" }, model.Pages[0].Items.OfType<LineItem>().Select(l => l.Color));
        }

        [Fact]
        public void AColorThatIsNotAColorIsARuntimeError()
        {
            string field = Field("d", "{o.cust}", inner: @"<Conditional property=""color"">'red'</Conditional>");
            RenderResult result = TryRender(Report("", @"<Details name=""D"" height=""12"">" + field + "</Details>"), new Provider(Orders));
            Assert.Null(result.PageModel);
            Diagnostic error = result.Diagnostics.First(d => d.Code == DiagnosticCodes.FormulaRuntime);
            Assert.Contains("'red'", error.Message);
            Assert.Contains("#RRGGBB", error.Message);
        }

        [Fact]
        public void ConditionalFormulasMustHaveThePropertysType()
        {
            string xml = Report("", @"<Details name=""D"" height=""12"">
      <Conditional property=""newPageAfter"">{o.id}</Conditional>"
                + Field("d", "{o.cust}", inner: @"<Conditional property=""color"">{o.id} = 1</Conditional>") + "</Details>");
            ValidationResult result = Validate(xml);
            Assert.False(result.IsValid);
            Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.TypeMismatch && d.Message.Contains("'newPageAfter' must give a boolean"));
            Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.TypeMismatch && d.Message.Contains("'color' must give a color"));
        }
    }
}
