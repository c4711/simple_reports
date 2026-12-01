using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Compare.Tests
{
    /// <summary>The rules of levels 1 and 2 (spec §8.3, AD35), one by one.</summary>
    public sealed class MatcherTests
    {
        private static RunOutcome Of(TextMatch match, string text) => match.Outcomes.Single(o => o.Run.Text == text);

        private static List<RunResult> Results(TextMatch match) => match.Outcomes.Select(o => o.Result).ToList();

        // ------------------------------------------------------------------ level 2

        [Theory]
        [InlineData(1.9, 0, "Pass")]
        [InlineData(2.1, 0, "Moved")]
        [InlineData(0, 11.9, "Pass")]    // one line is 1.2 × 10 pt
        [InlineData(0, 12.1, "Moved")]
        [InlineData(0, 300, "Moved")]
        public void ToleranceIsTwoPointsAndOneLine(double dx, double dy, string result)
        {
            TextMatch match = new Kit().Ours(1, 40, 100, "Rechnung 17").Reference(1, 40 + dx, 100 + dy, "Rechnung 17").Match();
            RunOutcome o = match.Outcomes.Single();
            Assert.Equal(result, o.Result.ToString());
            Assert.Equal(dx, o.Dx, 6);
            Assert.Equal(dy, o.Dy, 6);
        }

        [Fact]
        public void WhitespaceDoesNotCount()
        {
            // "Microsoft Print to PDF" misplaces blanks (K14): "4711v om".
            TextMatch match = new Kit().Ours(1, 40, 100, "4711 vom").Reference(1, 40, 100, "4711v om").Match();
            Assert.Equal(RunResult.Pass, match.Outcomes.Single().Result);
        }

        [Fact]
        public void BlankLinesAreNoRuns()
        {
            Assert.Empty(new Kit().Ours(1, 40, 100, "   ").Reference(1, 40, 100, "").Match().Outcomes);
        }

        [Fact]
        public void LeadingBlanksMoveTheAnchor()
        {
            // Two blanks of 0.278 em: the first glyph is 5.56 pt right of the line start (S3).
            TextMatch match = new Kit().Ours(1, 40, 100, "  Lange Str. 1").Reference(1, 45.6, 100, "Lange Str. 1").Match();
            Assert.Equal(RunResult.Pass, match.Outcomes.Single().Result);
            Assert.Equal(0.04, match.Outcomes.Single().Dx, 2);
        }

        [Fact]
        public void LeadingBlanksAreMeasuredWithTheFont()
        {
            string golden = Path.Combine(TestPaths.Root, "tests", "layout", "golden", "lay10_text_and_boxes.pagemodel.json");
            FontEntry serif = PageModelJsonReader.ReadFile(golden, new[] { TestPaths.Fonts }).Fonts.First();
            var model = new PageModelDocument("r", new[] { new FontEntry("f1", "Liberation Serif", false, false, Path.Combine(TestPaths.Fonts, "LiberationSerif-Regular.ttf"), serif.Hash) },
                new[] { new Page(1, 1, 500, 500, false, new PageItem[] { new TextItem(40, 100, "f1", 10, "#000000", "  x", 10, false, null, null) }) });
            Assert.Equal(45, ExpectedRun.FromPageModel(model).Single().X, 2);   // a blank of Liberation Serif is 0.25 em
        }

        [Fact]
        public void ARunOnANeighbouringPageIsAPageBreakDifference()
        {
            TextMatch match = new Kit().Both(1, 40, 100, "Kopf").Ours(2, 40, 100, "Zeile 2").Reference(1, 40, 120, "Zeile 2").Reference(2, 40, 100, "").Match();
            RunOutcome o = Of(match, "Zeile 2");
            Assert.Equal(RunResult.OtherPage, o.Result);
            Assert.Equal(1, o.FoundPage);
        }

        [Fact]
        public void AWrongNumberIsMissingAndTheReferencesTextIsShown()
        {
            TextMatch match = new Kit().Ours(1, 40, 100, "1.234,50").Reference(1, 40, 100, "1.234,60").Match();
            RunOutcome o = match.Outcomes.Single();
            Assert.Equal(RunResult.Missing, o.Result);
            Assert.Equal("1.234,60", o.ReferenceText);
            Assert.Empty(match.Extra);
            Assert.Equal(8, match.ExtraGlyphs);
        }

        [Fact]
        public void ANumberIsNotFoundInsideAnotherOneElsewhere()
        {
            TextMatch match = new Kit().Ours(1, 40, 100, "12").Reference(1, 40, 300, "9128").Match();
            Assert.Equal(RunResult.Missing, match.Outcomes.Single().Result);
            Assert.Equal("9128", match.Extra.Single().Text);
        }

        [Fact]
        public void LongRunsAreMatchedBeforeShortOnes()
        {
            // "EUR" must not take the letters of "EUR 5" although it comes first.
            TextMatch match = new Kit().Ours(1, 40, 100, "EUR").Ours(1, 41, 100, "EUR 5").Reference(1, 41, 100, "EUR 5").Reference(1, 40, 108, "EUR").Match();
            Assert.Equal(new[] { RunResult.Pass, RunResult.Pass }, Results(match));
            Assert.Equal(0, match.ExtraGlyphs);
        }

        [Fact]
        public void ARunInItsOwnPlaceKeepsItsGlyphs()
        {
            // The missing first value must not take the equal value of the next row from its own run.
            TextMatch match = new Kit().Ours(1, 40, 100, "0,00").Both(1, 40, 112, "0,00").Match();
            Assert.Equal(new[] { RunResult.Missing, RunResult.Pass }, Results(match));
        }

        [Fact]
        public void OverlappingTextsOnOneBaselineAreFoundInStreamOrder()
        {
            // An overflowing field: its glyphs interleave with its neighbour's when sorted by x (S3).
            var kit = new Kit().Both(1, 40, 100, "ABCDEFGHIJ", element: "A").Both(1, 62, 100, "0123456789", element: "B");
            Assert.Equal(new[] { RunResult.Pass, RunResult.Pass }, Results(kit.Match()));
        }

        [Fact]
        public void TextOnlyInTheReferenceIsExtra()
        {
            TextMatch match = new Kit().Both(1, 40, 100, "Summe").Reference(1, 200, 100, "nur Crystal").Match();
            ExtraText extra = match.Extra.Single();
            Assert.Equal(("nur Crystal", 1, 200.0, 100.0), (extra.Text, extra.Page, extra.X, extra.Y));
            Assert.Equal(10, match.ExtraGlyphs);
        }

        // ------------------------------------------------------------------ clipped text

        [Theory]
        [InlineData(40, "0123456")]      // the driver leaves out what lies outside the clip
        [InlineData(40, "0123456789")]   // a field is drawn whole (S3)
        public void ClippedTextMayBeCutInTheReference(double x, string shown)
        {
            TextMatch match = new Kit().Ours(1, 40, 100, "0123456789", clip: new Rect(40, 90, 33, 12)).Reference(1, x, 100, shown).Match();
            Assert.Equal(RunResult.Pass, match.Outcomes.Single().Result);
            Assert.Equal(0, match.ExtraGlyphs);
        }

        [Fact]
        public void ClippedTextMustShowWhatTheClipShows()
        {
            TextMatch match = new Kit().Ours(1, 40, 100, "0123456789", clip: new Rect(40, 90, 33, 12)).Reference(1, 40, 100, "012").Match();
            Assert.Equal(RunResult.Missing, match.Outcomes.Single().Result);
        }

        [Fact]
        public void TextCutAtItsStartIsFound()
        {
            // Right-aligned and too wide: 20 pt of the line lie left of the clip.
            TextMatch match = new Kit().Ours(1, 20, 100, "0123456789", clip: new Rect(40, 90, 30, 12)).Reference(1, 40, 100, "456789").Match();
            Assert.Equal(RunResult.Pass, match.Outcomes.Single().Result);
            Assert.True(match.Outcomes.Single().Clipped);
        }

        [Fact]
        public void TextOutsideItsClipIsNotExpected()
        {
            Assert.Empty(new Kit().Ours(1, 40, 130, "hidden", clip: new Rect(40, 90, 33, 12)).Reference(1, 40, 100, "").Match().Outcomes);
        }

        // ------------------------------------------------------------------ line breaks (AD26)

        private static Kit Paragraph(params string[] lines)
        {
            var kit = new Kit();
            for (int i = 0; i < lines.Length; i++) kit.Ours(1, 40, 100 + 11.4 * i, lines[i]);
            return kit;
        }

        [Fact]
        public void AParagraphBrokenDifferentlyIsALineBreakDifference()
        {
            TextMatch match = Paragraph("eins zwei", "drei vier fünf", "sechs").Reference(1, 40, 100, "eins zwei drei").Reference(1, 40, 111.4, "vier fünf").Reference(1, 40, 122.8, "sechs").Match();
            Assert.DoesNotContain(RunResult.Missing, Results(match));
            Assert.Contains(RunResult.LineBreak, Results(match));
            Assert.Equal(RunResult.Pass, Of(match, "sechs").Result);
            Assert.Equal(0, match.ExtraGlyphs);
        }

        [Fact]
        public void AParagraphWithOneLineMoreIsALineBreakDifference()
        {
            TextMatch match = Paragraph("eins zwei drei vier").Reference(1, 40, 100, "eins zwei drei").Reference(1, 40, 111.4, "vier").Match();
            Assert.Equal(RunResult.LineBreak, match.Outcomes.Single().Result);
            Assert.Equal(0, match.ExtraGlyphs);
        }

        [Fact]
        public void AParagraphThatContinuesOnTheNextPageIsFollowed()
        {
            TextMatch match = new Kit().Ours(1, 40, 800, "eins zwei").Ours(2, 40, 50, "drei vier")
                .Reference(1, 40, 800, "eins zwei drei").Reference(2, 40, 50, "vier").Match();
            Assert.DoesNotContain(RunResult.Missing, Results(match));
            Assert.Equal(0, match.ExtraGlyphs);
        }

        [Fact]
        public void AChangedWordInABrokenParagraphIsMissing()
        {
            TextMatch match = Paragraph("eins zwei", "drei vier fünf").Reference(1, 40, 100, "eins zwei drei").Reference(1, 40, 111.4, "vier fünX").Match();
            Assert.Equal(RunResult.Missing, Of(match, "drei vier fünf").Result);
        }

        [Fact]
        public void TextIsNotPutTogetherFromTheStartsOfSeveralRecords()
        {
            // Rows of one field, records in another order.
            TextMatch match = new Kit().Ours(1, 40, 100, "Brot Roggen dunkel").Reference(1, 40, 100, "Brot Weizen hell").Reference(1, 40, 111.4, "Roggen dunkel 10").Match();
            Assert.Equal(RunResult.Missing, match.Outcomes.Single().Result);
        }

        [Fact]
        public void TheSameLinesElsewhereHaveMoved()
        {
            TextMatch match = Paragraph("eins zwei", "drei vier").Reference(1, 40, 400, "eins zwei").Reference(1, 40, 411.4, "drei vier").Match();
            Assert.Equal(new[] { RunResult.Moved, RunResult.Moved }, Results(match));
        }

        // ------------------------------------------------------------------ level 1

        private static Kit Rows(params (string Ours, string Reference)[] rows)
        {
            var kit = new Kit();
            kit.Both(1, 40, 40, "Kopf", "PH");
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i].Ours.Length > 0) kit.Ours(1, 40, 60 + 14 * i, rows[i].Ours);
                if (rows[i].Reference.Length > 0) kit.Reference(1, 40, 60 + 14 * i, rows[i].Reference);
            }
            return kit;
        }

        [Fact]
        public void EqualPagesHaveEqualSections()
        {
            Assert.Empty(Rows(("A 1", "A 1"), ("B 2", "B 2")).Both(1, 40, 800, "Seite 1", "PF").Sections());
        }

        [Fact]
        public void RecordsThatTradePlacesLeaveTheSectionsEqual()
        {
            // Records with equal sort keys (Q38): other rows in the same places.
            Assert.Empty(Rows(("Anna", "Dora"), ("Berta", "Berta"), ("Dora", "Anna")).Sections());
        }

        [Fact]
        public void AWrongValueLeavesTheSectionsEqual()
        {
            Assert.Empty(Rows(("12,00", "13,00"), ("5,00", "5,00")).Sections());
        }

        [Fact]
        public void ASectionOnAnotherPageIsADifference()
        {
            List<SectionDifference> differences = Rows(("Anna", "Anna"), ("", "Berta")).Ours(2, 40, 60, "Berta").Both(2, 40, 74, "Carla").Sections();
            Assert.Equal(new[] { new SectionDifference(1, "PH, Details", "PH, Details × 2"), new SectionDifference(2, "Details × 2", "Details") }, differences);
        }

        [Fact]
        public void ASectionOnlyOursOrOnlyTheReferencesIsADifference()
        {
            Assert.Equal("PH, Details", Rows(("Anna", "Anna"), ("Berta", "")).Sections().Single().Reference);
            Assert.Equal("PH, Details, " + SectionSequence.Unknown, Rows(("Anna", "Anna"), ("", "Berta")).Sections().Single().Reference);
        }

        [Fact]
        public void SectionsInAnotherOrderAreADifference()
        {
            List<SectionDifference> differences = new Kit().Ours(1, 40, 100, "Summe 5", "GF").Ours(1, 40, 130, "Gruppe B", "GH")
                .Reference(1, 40, 100, "Gruppe B").Reference(1, 40, 130, "Summe 5").Sections();
            Assert.Equal(new SectionDifference(1, "GF, GH", "GH, GF"), differences.Single());
        }

        [Fact]
        public void SmallShiftsDoNotSwapSections()
        {
            Assert.Empty(new Kit().Ours(1, 40, 100, "links", "A").Ours(1, 200, 101, "rechts", "B").Reference(1, 40, 101.5, "links").Reference(1, 200, 100.5, "rechts").Sections());
        }

        [Fact]
        public void SubreportSectionsCarryTheirSubreport()
        {
            Assert.Equal(("Lines/Details", "Amount"), SectionSequence.Split("subreport:Lines/section:Details/elem:Amount"));
            Assert.Equal(("Details a", ""), SectionSequence.Split("section:Details a"));
        }
    }
}
