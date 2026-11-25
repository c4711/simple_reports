using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests
{
    /// <summary>
    /// The engine rules found while matching Crystal on the host reports in S3 (doc/checks/S3_parity.md),
    /// on small synthetic reports.
    /// </summary>
    public sealed class ParityRuleTests
    {
        private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

        private const string Data = @"
  <Data>
    <Table name=""t"" alias=""t"">
      <Field name=""g"" type=""string""/>
      <Field name=""v"" type=""currency""/>
      <Field name=""n"" type=""number""/>
    </Table>
  </Data>";

        private static RowSet Rows(params (string G, decimal V, double N)[] rows) => new RowSet(
            new[]
            {
                new RowField(new FieldRef("t", "g"), FieldType.String),
                new RowField(new FieldRef("t", "v"), FieldType.Currency),
                new RowField(new FieldRef("t", "n"), FieldType.Number),
            },
            rows.Select(r => new[] { Value.FromString(r.G), Value.FromCurrency(r.V), Value.FromNumber(r.N) }).ToList());

        private static PageModelDocument Render(string body, RowSet rows)
        {
            string xml = "<Report xmlns=\"urn:simplereports:v1\" name=\"t\">" + body + "</Report>";
            string path = Path.Combine(Path.GetTempPath(), "sr-parity-" + Guid.NewGuid().ToString("N") + ".report.xml");
            File.WriteAllText(path, xml);
            try
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }));
                ReportDefinition definition = processor.Load(path);
                RenderResult result = processor.Render(definition, new RenderRequest(German, new DateTime(2026, 11, 19)), new InMemoryDataProvider(rows), CancellationToken.None);
                Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
                return result.PageModel!;
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static List<TextItem> Texts(PageModelDocument model, int page) => model.Pages[page - 1].Items.OfType<TextItem>().ToList();

        [Fact]
        public void SummariesRunningTotalsNextAndFormulaReferences()
        {
            string body = @"<Page size=""A4"" margins=""20 20 20 20""/>" + Data + @"
  <Formulas><Formula name=""neg"" type=""currency"">-{t.v}</Formula></Formulas>
  <Groups><Group name=""G1"" on=""{t.g}""/></Groups>
  <RunningTotals><RunningTotal name=""rt"" fn=""sum"" of=""{t.v}"" reset=""change"" resetOn=""{t.g}""/></RunningTotals>
  <Sections>
    <Details height=""12"" suppress=""true""/>
    <GroupFooter group=""G1"" height=""12"">
      <Field name=""sum"" x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""Sum ({@neg}, {t.g})"" format=""#,##0.00""/>
      <Field name=""rt"" x=""100"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{#rt}"" format=""#,##0.00""/>
      <Field name=""last"" x=""200"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""'last'"">
        <Conditional property=""suppress"">not IsNull({t.g}) and Next({t.g}) &lt;&gt; ''</Conditional>
      </Field>
    </GroupFooter>
    <ReportFooter height=""12"">
      <Field name=""total"" x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""Sum ({t.v})"" format=""#,##0.00""/>
      <Field name=""pages"" x=""200"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""PageNofM""/>
    </ReportFooter>
  </Sections>";
            PageModelDocument model = Render(body, Rows(("a", 1.5m, 1), ("a", 2m, 2), ("b", 10m, 3)));
            List<string> texts = Texts(model, 1).Select(t => t.Text).ToList();

            Assert.Equal(new[] { "-3,50", "3,50", "-10,00", "10,00", "last", "13,50", "Seite 1 von 1" }, texts);
        }

        [Fact]
        public void SectionWithAStraddlingElementMovesWholeAndStartsAtItsFirstElement()
        {
            // Body: 100 pt. Details: 30 pt with a field at y = 4 (h 20). Three rows fit (90 pt); the fourth row's field
            // straddles the cut at 10 pt, so the whole row moves and its field starts at the top of the next body.
            string body = @"<Page size=""A4"" margins=""20 20 721.89 20""/>" + Data + @"
  <Sections>
    <Details height=""30"">
      <Field name=""n"" x=""0"" y=""4"" w=""100"" h=""20"" font=""Liberation Sans"" value=""{t.n}"" format=""0"" align=""right""/>
    </Details>
  </Sections>";
            PageModelDocument model = Render(body, Rows(("a", 0, 1), ("a", 0, 2), ("a", 0, 3), ("a", 0, 4), ("a", 0, 5)));

            Assert.Equal(new[] { "1", "2", "3" }, Texts(model, 1).Select(t => t.Text));
            TextItem first = Texts(model, 1)[0], moved = Texts(model, 2)[0];
            Assert.Equal("4", moved.Text);
            Assert.Equal(first.Baseline - 4, moved.Baseline, 2);
            Assert.Equal(moved.Baseline + 30, Texts(model, 2)[1].Baseline, 2);
        }

        [Fact]
        public void SectionWhoseElementsFitAboveTheCutPrintsAndTheRestOfThePageStaysEmpty()
        {
            // Body: 100 pt. Details: 30 pt, field at y = 0 (h 9): the fourth row is cut after 10 pt; its field is above
            // the cut, so the row prints and only empty space continues - the next row starts a new page.
            string body = @"<Page size=""A4"" margins=""20 20 721.89 20""/>" + Data + @"
  <Sections>
    <Details height=""30"">
      <Field name=""n"" x=""0"" y=""0"" w=""100"" h=""9"" font=""Liberation Sans"" size=""7pt"" value=""{t.n}"" format=""0""/>
    </Details>
  </Sections>";
            PageModelDocument model = Render(body, Rows(("a", 0, 1), ("a", 0, 2), ("a", 0, 3), ("a", 0, 4), ("a", 0, 5)));

            Assert.Equal(new[] { "1", "2", "3", "4" }, Texts(model, 1).Select(t => t.Text));
            Assert.Equal(new[] { "5" }, Texts(model, 2).Select(t => t.Text));
        }

        [Fact]
        public void GroupHeaderRepeatsOnlyWhenItFitCompletely()
        {
            // Body: 100 pt. Header 30 pt (repeat on new page, field 9 pt high), details 30 pt (field 12 pt high).
            string body = @"<Page size=""A4"" margins=""20 20 721.89 20""/>" + Data + @"
  <Groups><Group name=""G1"" on=""{t.g}""/></Groups>
  <Sections>
    <GroupHeader group=""G1"" height=""30"" repeatOnNewPage=""true"">
      <Field name=""h"" x=""0"" y=""0"" w=""100"" h=""9"" font=""Liberation Sans"" size=""7pt"" value=""'H ' &amp; {t.g}""/>
    </GroupHeader>
    <Details height=""30"">
      <Field name=""n"" x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{t.n}"" format=""0""/>
    </Details>
  </Sections>";

            // Group b's header starts at 90 pt: it is cut (only empty space continues), so page 2 does not repeat it.
            PageModelDocument cut = Render(body, Rows(("a", 0, 1), ("a", 0, 2), ("b", 0, 3), ("b", 0, 4)));
            Assert.Equal(new[] { "H a", "1", "2", "H b" }, Texts(cut, 1).Select(t => t.Text));
            Assert.Equal(new[] { "3", "4" }, Texts(cut, 2).Select(t => t.Text));

            // Group a's header fit completely; its details continue on page 2, which repeats the header.
            PageModelDocument full = Render(body, Rows(("a", 0, 1), ("a", 0, 2), ("a", 0, 3), ("a", 0, 4)));
            Assert.Equal(new[] { "H a", "1", "2" }, Texts(full, 1).Select(t => t.Text));
            Assert.Equal(new[] { "H a", "3", "4" }, Texts(full, 2).Select(t => t.Text));
        }

        [Fact]
        public void LeftAlignedNumbersKeepTheMinusSignPlace()
        {
            string body = @"<Page size=""A4"" margins=""20 20 20 20""/>" + Data + @"
  <Sections>
    <Details height=""12"">
      <Field name=""n"" x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{t.n}"" format=""0""/>
      <Field name=""g"" x=""100"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{t.g}""/>
      <Field name=""c"" x=""200"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" align=""center"" value=""{t.n}"" format=""0""/>
    </Details>
  </Sections>";
            PageModelDocument model = Render(body, Rows(("x", 0, 5), ("y", 0, -5)));
            List<TextItem> t = Texts(model, 1);
            TextItem centred = t.First(i => i.Source!.EndsWith("elem:c", StringComparison.Ordinal));
            double expected = 220 + (100 - centred.Width + 3.335) / 2;   // half the minus sign when centred
            Assert.InRange(centred.X, expected - 0.02, expected + 0.02);

            var left = t.Where(i => i.Source!.EndsWith("elem:n", StringComparison.Ordinal)).ToList();
            Assert.Equal(20 + 3.33, left.Single(i => i.Text == "5").X, 2);   // width of "-" in Liberation Sans 10 pt
            Assert.Equal(20, left.Single(i => i.Text == "-5").X, 2);
            Assert.Equal(120, t.Single(i => i.Text == "x").X, 2);
        }

        [Fact]
        public void SuppressIfDuplicatedAppliesInDetailsAndRestartsOnEachPage()
        {
            string body = @"<Page size=""A4"" margins=""20 20 761.89 20""/>" + Data + @"
  <Sections>
    <Details height=""20"">
      <Field name=""g"" x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{t.g}"" suppressIfDuplicated=""true""/>
      <Field name=""n"" x=""100"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{t.n}"" format=""0""/>
    </Details>
  </Sections>";
            // Body 60 pt: three rows per page.
            PageModelDocument model = Render(body, Rows(("a", 0, 1), ("a", 0, 2), ("a", 0, 3), ("a", 0, 4)));

            Assert.Equal(new[] { "a", "1", "2", "3" }, Texts(model, 1).Select(t => t.Text));
            Assert.Equal(new[] { "a", "4" }, Texts(model, 2).Select(t => t.Text));
        }

        [Fact]
        public void FieldsPrintOneClippedLineAndTextObjectsWrapAtSpaces()
        {
            // S3, refined by WP6 (doc/checks/WP6_text.md): a field less than 1.5 lines high prints one clipped line, a
            // taller one wraps; a fixed box shows each line whose top is at least a quarter line above its bottom; a
            // one-line left-aligned text object prints its text up to the box edge.
            string body = @"<Page size=""A4"" margins=""20 20 20 20""/>" + Data + @"
  <Sections>
    <Details height=""40"">
      <Field name=""f"" x=""0"" y=""0"" w=""40"" h=""12"" font=""Liberation Sans"" value=""'alpha beta gamma'""/>
      <Field name=""h"" x=""50"" y=""0"" w=""40"" h=""30"" font=""Liberation Sans"" value=""'alpha beta gamma'""/>
      <Text name=""t"" x=""100"" y=""0"" w=""40"" h=""30"" font=""Liberation Sans"">alpha beta gamma</Text>
      <Text name=""u"" x=""200"" y=""0"" w=""40"" h=""12"" font=""Liberation Sans"">TS-Preisänderung</Text>
    </Details>
  </Sections>";
            List<TextItem> t = Texts(Render(body, Rows(("a", 0, 1))), 1);

            TextItem field = t.Single(i => i.Source!.EndsWith("elem:f", StringComparison.Ordinal));
            Assert.Equal("alpha beta gamma", field.Text);
            Assert.NotNull(field.Clip);
            Assert.Equal(new[] { "alpha", "beta", "gamma" }, t.Where(i => i.Source!.EndsWith("elem:h", StringComparison.Ordinal)).Select(i => i.Text));
            List<TextItem> text = t.Where(i => i.Source!.EndsWith("elem:t", StringComparison.Ordinal)).ToList();
            Assert.Equal(new[] { "alpha", "beta", "gamma" }, text.Select(i => i.Text));
            Assert.Null(text[1].Clip);
            Assert.NotNull(text[2].Clip);   // 2.58 lines high: the third line shows, clipped at the box
            TextItem u = t.Single(i => i.Source!.EndsWith("elem:u", StringComparison.Ordinal));
            Assert.Equal("TS-Preisänderung", u.Text);
            Assert.NotNull(u.Clip);
        }
    }
}
