using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests
{
    /// <summary>Phase 0b spike: definition, formulas, data phase and layout on the spike report.</summary>
    public sealed class SpikeCoreTests
    {
        private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

        private static RenderResult Render(Action<RenderRequest>? configure = null)
        {
            var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }));
            ReportDefinition definition = processor.Load(TestPaths.SpikeReport);
            var request = new RenderRequest(German, new DateTime(2026, 11, 19, 10, 30, 0));
            configure?.Invoke(request);
            return processor.Render(definition, request, new InMemoryDataProvider(SpikeData.Orders()), CancellationToken.None);
        }

        [Theory]
        [InlineData("12mm", 34.02)]
        [InlineData("0.5in", 36)]
        [InlineData("72pt", 72)]
        [InlineData("1440tw", 72)]
        [InlineData("10", 10)]
        public void LengthsAreParsedToPoints(string text, double expected)
        {
            // T-DEF-02
            Assert.True(Units.TryParseLength(text, out double pt));
            Assert.Equal(expected, pt);
        }

        [Fact]
        public void LayoutPutsHeadersFootersAndGroupsOnEveryPage()
        {
            RenderResult result = Render();
            PageModelDocument model = result.PageModel!;
            int pages = model.Pages.Count;

            foreach (PageModel.Page page in model.Pages)
            {
                var texts = page.Items.OfType<TextItem>().ToList();
                // Page header on every page, page footer with the resolved page count.
                Assert.Contains(texts, t => t.Text == "Synthetic order list");
                Assert.Contains(texts, t => t.Text == "19.11.2026");
                Assert.Contains(texts, t => t.Text == "Seite " + page.Number + " von " + pages);   // S3: German culture, as the German Crystal runtime prints it
                // Nothing below the page footer, nothing above the top margin.
                Assert.All(texts, t => Assert.InRange(t.Baseline, 42.52, 841.89 - 42.52));
            }

            // Report header only on page 1, before the page header; report footer on the last page.
            var first = model.Pages[0].Items.OfType<TextItem>().ToList();
            Assert.Equal("Orders by customer", first[0].Text);
            Assert.True(first.First(t => t.Text == "Synthetic order list").Baseline > first[0].Baseline);
            Assert.Contains(model.Pages[pages - 1].Items.OfType<TextItem>(), t => t.Text == "End of report");

            // One group header per customer, in name order; details in date order within a group.
            var groupNames = model.Pages.SelectMany(p => p.Items.OfType<TextItem>())
                .Where(t => t.Source != null && t.Source.EndsWith("/elem:{cust.Name}", StringComparison.Ordinal)).Select(t => t.Text).ToList();
            Assert.Equal(new[] { "Alpha Trading", "Bravo Supplies", "Charlie & Sons", "Delta Logistics", "Echo Market", "Foxtrot Foods", "Golf Garage", "Hotel Halle" }, groupNames);
        }

        [Fact]
        public void AmountsAreRightAlignedAndFormattedInTheCulture()
        {
            PageModelDocument model = Render().PageModel!;
            var amounts = model.Pages.SelectMany(p => p.Items.OfType<TextItem>())
                .Where(t => t.Source != null && t.Source.EndsWith("/elem:{ord.Amount}", StringComparison.Ordinal)).ToList();
            Assert.Equal(150, amounts.Count);
            // Right edge = left margin 56.69 + x 382.68 + w 113.39 (each length rounded to 0.01 pt).
            Assert.All(amounts, t => Assert.InRange(t.X + t.Width, 552.76 - 0.02, 552.76 + 0.02));
            var expected = SpikeData.Orders().Rows.Select(r => r[3].AsCurrency.ToString("#,##0.00", German)).OrderBy(s => s, StringComparer.Ordinal);
            Assert.Equal(expected, amounts.Select(t => t.Text).OrderBy(s => s, StringComparer.Ordinal));
            Assert.Contains(amounts, t => t.Text.Contains(".") && t.Text.EndsWith(",25", StringComparison.Ordinal));
        }

        [Fact]
        public void ParameterDrivesTheSelection()
        {
            RenderResult result = Render(r => r.Parameters["MinAmount"] = 1500m);
            int expected = SpikeData.Orders().Rows.Count(r => r[3].AsCurrency >= 1500m);
            Assert.Equal(expected, result.RowCount);
            Assert.True(expected > 0 && expected < 150);
        }

        [Fact]
        public void UnknownFieldInRuntimeSelectionIsReportedWithSuggestion()
        {
            RenderResult result = Render(r => r.RecordSelection = "{ord.Amout} > 5");
            Assert.Null(result.PageModel);
            Diagnostic d = Assert.Single(result.Diagnostics, x => x.Severity == DiagnosticSeverity.Error);
            Assert.Equal("SR1101", d.Code);
            Assert.Contains("Did you mean {ord.Amount}?", d.Message);
            Assert.Equal(1, d.Location.Column);
        }

        [Fact]
        public void SelectionTranslatorPushesOnlyWhatCrystalPushes()
        {
            Node node = Parser.Parse("{a.x} = {?p} and Trim({a.y}) = 'q' and (5 < {a.z} or isnull({a.w}))");
            var parameters = new Dictionary<string, Value>(StringComparer.OrdinalIgnoreCase) { { "p", Value.FromNumber(3) } };
            IReadOnlyList<FilterNode> filters = SelectionTranslator.Translate(node, parameters);

            Assert.Equal(2, filters.Count);
            var compare = Assert.IsType<CompareFilter>(filters[0]);
            Assert.Equal(CompareOp.Equal, compare.Op);
            Assert.Equal(3, compare.Value.AsNumber);
            var or = Assert.IsType<OrFilter>(filters[1]);
            var flipped = Assert.IsType<CompareFilter>(or.Operands[0]);
            Assert.Equal(CompareOp.Greater, flipped.Op);
            Assert.IsType<IsNullFilter>(or.Operands[1]);
        }

        [Fact]
        public void StringComparisonFollowsCrystal()
        {
            // K8: culture collation with trailing blanks ignored; case-sensitive unless the report option says otherwise.
            var sensitive = new CrystalSemantics(German, caseInsensitiveStrings: false);
            var insensitive = new CrystalSemantics(German, caseInsensitiveStrings: true);
            Assert.Equal(0, sensitive.Compare(Value.FromString("Straße "), Value.FromString("Strasse")));
            Assert.NotEqual(0, sensitive.Compare(Value.FromString("abc"), Value.FromString("ABC")));
            Assert.Equal(0, insensitive.Compare(Value.FromString("abc"), Value.FromString("ABC")));
        }

        [Fact]
        public void BrokenXmlAndUnknownElementsGiveDiagnostics()
        {
            var bag = new DiagnosticBag();
            string xml = "<Report xmlns=\"urn:simplereports:v1\" name=\"x\"><Sections><Details height=\"5mm\"><Barcode/></Details></Sections></Report>";
            ReportDefinition? definition = ReportReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "x.report.xml", bag);
            Assert.Null(definition);
            Diagnostic d = Assert.Single(bag.Items);
            Assert.Equal("SR1001", d.Code);
            Assert.Equal(1, d.Location.Line);
        }

        [Fact]
        public void DtdIsRejected()
        {
            // §9 security: no DTD processing (XXE).
            var bag = new DiagnosticBag();
            string xml = "<!DOCTYPE Report [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><Report xmlns=\"urn:simplereports:v1\" name=\"&x;\"/>";
            Assert.Null(ReportReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "x.report.xml", bag));
            Assert.Equal("SR1002", Assert.Single(bag.Items).Code);
        }
    }
}
