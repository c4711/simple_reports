using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Data;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;
using Xunit.Abstractions;
using static SimpleReports.Core.Tests.Layout.LayoutKit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// RK20 and RK22 (implementation plan §6) measured on WP8 case w12: 120 records with a growing paragraph in Arial
    /// 10 pt (200 pt wide) and the same text in Times New Roman 12 pt (150 pt wide), compared with Crystal's printout.
    /// The thresholds pin the measured result so that a change in line breaking or line pitch shows up.
    /// </summary>
    public sealed class ParagraphMeasurementTests
    {
        private readonly ITestOutputHelper _output;

        public ParagraphMeasurementTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static readonly string[] Words =
        {
            "Rechnung", "Kunde", "Lieferung", "und", "der", "die", "das", "mit", "Betrag", "offen", "bitte", "Zahlung", "innerhalb",
            "von", "Tagen", "ohne", "Abzug", "Vertrag", "gemäß", "Anlage", "Position", "Menge", "Preis", "netto", "brutto",
            "Mehrwertsteuer", "Hinweis", "Abholung", "Termin", "vereinbart", "Ersatzteil", "Wartung", "Reparatur", "a", "in",
            "Straßenverkehrsordnung", "Fahrzeug", "Kennzeichen", "Halter", "Versicherung", "Schaden", "Gutachten", "Werkstatt",
        };

        /// <summary>The paragraphs of the generator (spikes/WP8_layout, Paragraphs(120)): same seed, same words.</summary>
        private static RowSet Paragraphs(int count)
        {
            uint seed = 12345;
            uint Next()
            {
                seed = unchecked(seed * 1664525 + 1013904223);
                return seed >> 8;
            }
            var rows = new List<(int, string, string)>();
            for (int i = 1; i <= count; i++)
            {
                int n = 3 + (int)(Next() % 40);
                var sb = new StringBuilder("P" + i.ToString("D3", CultureInfo.InvariantCulture));
                for (int k = 0; k < n; k++)
                {
                    sb.Append(' ').Append(Words[Next() % (uint)Words.Length]);
                    if (Next() % 9 == 0) sb.Append(',');
                }
                sb.Append('.');
                rows.Add((i, "G1", sb.ToString()));
            }
            return Rows(rows);
        }

        /// <summary>The lines of one column in reading order, cut into paragraphs at "Pnnn".</summary>
        private static List<List<(int Page, double Y, string Text)>> Split(IEnumerable<(int Page, double Y, string Text)> lines)
        {
            var result = new List<List<(int, double, string)>>();
            foreach (var line in lines)
            {
                if (line.Text.StartsWith("P", StringComparison.Ordinal) && line.Text.Length > 4 && line.Text.Substring(1, 3).All(c => c >= '0' && c <= '9'))
                    result.Add(new List<(int, double, string)>());
                if (result.Count > 0) result[result.Count - 1].Add(line);
            }
            return result;
        }

        [CrystalFact]
        public void LineBreaksAndLinePitchOfGrowingParagraphs()
        {
            string body = Section("Details", "D", 340,
                Field("P", "{T.txt}", 0, 0, 4000, 240, grow: true) + Field("Q", "{T.txt}", 4400, 0, 3000, 290, grow: true, size: 12, font: "Times New Roman"));
            string xml = Frame("w12", body).Replace("\"Liberation Sans\"", "\"Arial\"");
            PageModelDocument model = Render(xml, Paragraphs(120), fonts: WindowsFonts).PageModel!;

            List<string[]> crystal = File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "layout", "crystal", "wp8_crystal.tsv"))
                .Select(l => l.Split('\t')).Where(c => c[0] == "w12_paragraphs" && c[2] == "text" && c[7] != "PAGEHEADER" && c[7] != "PAGEFOOTER").ToList();
            var report = new StringBuilder();
            int identicalTotal = 0, countTotal = 0, paragraphsTotal = 0;
            foreach (var (name, x) in new[] { ("Arial 10", 18.0), ("Times 12", 238.0) })
            {
                var theirs = Split(crystal.Where(c => Math.Abs(double.Parse(c[4], CultureInfo.InvariantCulture) - x) < 1)
                    .Select(c => (int.Parse(c[1], CultureInfo.InvariantCulture), double.Parse(c[3], CultureInfo.InvariantCulture), c[7])));
                var ours = Split(model.Pages.SelectMany(p => p.Items.OfType<TextItem>().Where(t => Math.Abs(t.X - x) < 1 && t.Source!.EndsWith("elem:" + (x < 100 ? "P" : "Q"), StringComparison.Ordinal))
                    .Select(t => (p.Number, t.Baseline, t.Text))));
                Assert.Equal(120, theirs.Count);
                Assert.Equal(120, ours.Count);
                int identical = 0, otherCount = 0;
                var pitches = new List<double>();
                for (int i = 0; i < 120; i++)
                {
                    if (theirs[i].Select(l => l.Text).SequenceEqual(ours[i].Select(l => l.Text))) identical++;
                    if (theirs[i].Count != ours[i].Count) otherCount++;
                    for (int k = 1; k < theirs[i].Count; k++)
                        if (theirs[i][k].Page == theirs[i][k - 1].Page) pitches.Add(theirs[i][k].Y - theirs[i][k - 1].Y);
                }
                identicalTotal += identical;
                countTotal += otherCount;
                paragraphsTotal += 120;
                var ourPitches = new List<double>();
                for (int i = 0; i < 120; i++)
                    for (int k = 1; k < ours[i].Count; k++)
                        if (ours[i][k].Page == ours[i][k - 1].Page) ourPitches.Add(ours[i][k].Y - ours[i][k - 1].Y);
                report.AppendLine(name + ": identical breaks " + identical + "/120, other line count " + otherCount
                    + " (lines ours " + ours.Sum(p => p.Count) + ", Crystal " + theirs.Sum(p => p.Count) + ")"
                    + ", pitch Crystal " + pitches.Average().ToString("F4", CultureInfo.InvariantCulture)
                    + " ours " + ourPitches.Average().ToString("F4", CultureInfo.InvariantCulture)
                    + "; first record per page Crystal " + string.Join(",", theirs.Select((p, i) => (p, i)).Where(x => x.i == 0 || x.p[0].Page != theirs[x.i - 1][theirs[x.i - 1].Count - 1].Page).Select(x => x.i + 1))
                    + " ours " + string.Join(",", ours.Select((p, i) => (p, i)).Where(x => x.i == 0 || x.p[0].Page != ours[x.i - 1][ours[x.i - 1].Count - 1].Page).Select(x => x.i + 1)));
            }
            int crystalPages = crystal.Max(c => int.Parse(c[1], CultureInfo.InvariantCulture));
            report.AppendLine("pages: ours " + model.Pages.Count + ", Crystal " + crystalPages);
            _output.WriteLine(report.ToString());

            // Measured 2026-11-24 (WP8, doc/checks/WP8_layout.md): identical breaks 90 + 101 of 240, other line count 7 + 6;
            // ours 19 pages, Crystal 18 (RK20, RK22). A break slack fitted to this data fails on K2's paragraphs, so AD26 stands.
            Assert.True(identicalTotal >= paragraphsTotal * 0.75, report.ToString());
            Assert.True(countTotal <= paragraphsTotal * 0.10, report.ToString());
            Assert.InRange(model.Pages.Count, crystalPages - 1, crystalPages + 1);
        }
    }
}
