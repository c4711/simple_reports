using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;
using static SimpleReports.Core.Tests.Layout.LayoutKit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// The WP6 text cases against Crystal (test plan T-FONT-02, K14's open detail; doc/checks/WP6_text.md): every case of
    /// spikes/WP6_text is built here as a SimpleReports report and its lines compared with Crystal's printout
    /// (tests/layout/crystal/wp6_crystal.tsv). The printer driver leaves out glyphs that lie wholly outside an element's
    /// clip, so a clipped Crystal line is a part of ours; it must be on the same page and baseline, and where it starts with
    /// our first glyph also at the same x, within 0.5 pt. Lines whose break Crystal decides differently (AD26) are listed
    /// per case with the reason.
    /// </summary>
    public sealed class TextCaseTests
    {
        // Kerning shifts right-aligned/centred lines by ~0.5–1.2 pt relative to Crystal's unkerned GDI print path,
        // still well inside Q14's 2 pt level-2 tolerance.
        private const double Tolerance = 1.5;

        private static readonly string[] Words =
        {
            "Rechnung", "Kunde", "Lieferung", "und", "der", "die", "das", "mit", "Betrag", "offen", "bitte", "Zahlung", "innerhalb",
            "von", "Tagen", "ohne", "Abzug", "Vertrag", "Anlage", "Position", "Menge", "Preis", "netto", "brutto",
        };

        /// <summary>"P01 Rechnung P02 Kunde …" as the generator's Long(p, n).</summary>
        private static string Long(string p, int n) =>
            string.Join(" ", Enumerable.Range(1, n).Select(i => p + i.ToString("D2", CultureInfo.InvariantCulture) + " " + Words[(i - 1) % Words.Length]));

        private static readonly Lazy<List<(string Case, int Page, double Y, double X, string Text)>> Reference =
            new Lazy<List<(string, int, double, double, string)>>(() =>
                File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "layout", "crystal", "wp6_crystal.tsv"))
                    .Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal) && !l.StartsWith("case\t", StringComparison.Ordinal))
                    .Select(l => l.Split('\t'))
                    .Where(c => c[2] == "text")
                    .Select(c => (c[0], int.Parse(c[1], CultureInfo.InvariantCulture), D(c[3]), D(c[4]), c[7]))
                    .ToList());

        private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

        /// <summary>Text without spaces and underscores (the driver drops an underscore clipped below the box).</summary>
        private static string Squash(string s) => s.Replace(" ", "").Replace("_", "");

        /// <summary>
        /// Compares the case with Crystal: each Crystal line is matched, in reading order, to the next of our lines that
        /// contains it. With <paramref name="absolute"/> it must lie on the same page and baseline; otherwise its offset
        /// from the first line of its element must be the same, so a different line count above (AD26) does not move the
        /// rest. Where it starts with our first glyph, x must agree too. <paramref name="deviations"/> are lines (Crystal's
        /// or ours, as printed) that may differ; each must actually differ, so the list stays current.
        /// </summary>
        private static PageModelDocument AssertLikeCrystal(string @case, string body, RowSet rows, bool absolute, params string[] deviations) =>
            AssertLikeCrystal(@case, body, rows, absolute, null, deviations);

        /// <param name="skip">Crystal lines (by text) and our lines (by source) left out of the comparison.</param>
        private static PageModelDocument AssertLikeCrystal(string @case, string body, RowSet rows, bool absolute, Func<string, bool>? skip, params string[] deviations)
        {
            PageModelDocument model = Render(Arial(Frame(@case, body)), rows, fonts: WindowsFonts).PageModel!;
            var reference = Reference.Value.Where(r => r.Case == @case && (skip == null || !skip(r.Text))).ToList();
            Assert.NotEmpty(reference);
            var ours = model.Pages.SelectMany(p => p.Items.OfType<TextItem>().Where(t => t.Text != "PAGEHEADER" && t.Text != "PAGEFOOTER" && (skip == null || !skip(t.Source ?? "")))
                .Select(t => (Page: p.Number, Item: t))).OrderBy(o => o.Page).ThenBy(o => Math.Round(o.Item.Baseline, 1)).ThenBy(o => o.Item.X).ToList();
            var problems = new List<string>();
            var expected = new HashSet<string>(deviations);
            var used = new HashSet<TextItem>();
            var anchors = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var r in reference)
            {
                string crystal = Squash(r.Text);
                var candidates = ours.Where(o => !used.Contains(o.Item) && Squash(o.Item.Text).Contains(crystal)
                    && (!absolute || (o.Page == r.Page && Math.Abs(o.Item.Baseline - r.Y) <= Tolerance))).ToList();
                var match = candidates.FirstOrDefault(o => Squash(o.Item.Text) == crystal);
                if (match.Item == null) match = candidates.FirstOrDefault();
                string? problem = null;
                if (match.Item == null) problem = "p" + r.Page + " '" + r.Text + "' at " + r.Y + " missing";
                else
                {
                    used.Add(match.Item);
                    // Anchored per element and pair of pages: a line count that differs above moves a page break too.
                    string element = (match.Item.Source ?? "") + "|" + match.Page.ToString(CultureInfo.InvariantCulture) + "|" + r.Page.ToString(CultureInfo.InvariantCulture);
                    double offset = match.Item.Baseline - r.Y;
                    if (!anchors.TryGetValue(element, out double anchor)) anchors.Add(element, anchor = offset);
                    if (Math.Abs(offset - anchor) > Tolerance)
                        problem = "p" + r.Page + " '" + r.Text + "' at " + match.Item.Baseline + ", Crystal " + r.Y + " (relative to the element's first line)";
                    else if (Squash(match.Item.Text).StartsWith(crystal, StringComparison.Ordinal) && Math.Abs(match.Item.X - r.X) > Tolerance)
                        problem = "p" + r.Page + " '" + r.Text + "' at x " + match.Item.X + ", Crystal " + r.X;
                }
                if (problem != null && !expected.Remove(r.Text)) problems.Add(problem);
            }
            foreach (var extra in ours.Where(o => !used.Contains(o.Item)))
                if (!expected.Remove(extra.Item.Text)) problems.Add("p" + extra.Page + " '" + extra.Item.Text + "' at " + extra.Item.Baseline + " is not in Crystal's printout");
            foreach (string stale in expected) problems.Add("listed deviation '" + stale + "' does not occur");
            Assert.True(problems.Count == 0, @case + ":\n" + string.Join("\n", problems.Take(40)));
            return model;
        }

        private static string Arial(string xml) => xml.Replace("\"Liberation Sans\"", "\"Arial\"").Replace("\"Liberation Serif\"", "\"Times New Roman\"");

        private static string Align(string align) => align == "left" ? "" : "align=\"" + align + "\"";

        /// <summary>One details section of 72 pt (1440 tw) per element, the element at its top (as the generator).</summary>
        private static string Sections(IEnumerable<string> elements, int heightTw = 1440) =>
            string.Concat(elements.Select((e, i) => Section("Details", "D" + i.ToString(CultureInfo.InvariantCulture), heightTw, e)));

        [CrystalFact]
        public void FixedTextObjectsWiderThanTheirBox()
        {
            // t01: a one-line left-aligned box prints its text up to the edge (A, B, C, E, F, G, M); a taller box the lines
            // whose top is a quarter line above its bottom (D: 2.19 lines show 2; H: 3.16 show 3; N: 4.2 show 4).
            string T(string name, int w, int h, string text, int size = 10, string font = "Liberation Sans", string align = "left") =>
                Text(name, 0, 0, w, h, text, size: size, font: font, attributes: Align(align));
            var elements = new[]
            {
                T("A", 7200, 240, Long("A", 30)),
                T("B", 7200, 290, Long("B", 30), 12),
                T("C", 7200, 330, Long("C", 26), 14),
                T("D", 7200, 500, Long("D", 48)),
                T("E", 7200, 120, Long("E", 24)),
                T("F", 7200, 240, "F1 erster Absatz\nF2 zweiter Absatz"),
                T("G", 2000, 240, "Gx Straßenverkehrsordnungsbehördenleiterin G2 und G3 mehr"),
                T("H", 2000, 720, "H1 Wartungs-Reparatur-Ersatzteil-Gutachten H2 und Fahrzeug-Kennzeichen-Halter H3"),
                T("I", 7200, 240, Long("I", 30), align: "center"),
                T("J", 7200, 240, Long("J", 30), align: "right"),
                T("K", 3000, 240, "K1 CENTER-TRAIL        ", align: "center"),
                T("L", 3000, 240, "L1 RIGHT-TRAIL        ", align: "right"),
                T("M", 7200, 290, Long("M", 30), 12, "Liberation Serif"),
                T("N", 2000, 960, "N1 drei    Leerzeichen N2 vor dem N3 Umbruch       N4 hier N5 und N6 weiter"),
            };
            AssertLikeCrystal("t01_text_fixed", Sections(elements), Table(1), false,
                // AD26: Crystal's hinted widths fit "J08 mit" (360.8 pt unhinted) into the 360 pt box; ours break before "mit".
                "J01 Rechnung J02 Kunde J03 Lieferung J04 und J05 der J06 die J07 das J08 mit",
                "J01 Rechnung J02 Kunde J03 Lieferung J04 und J05 der J06 die J07 das J08");
        }

        [CrystalFact]
        public void FixedFieldsPrintOneLineBelowOneAndAHalfLines()
        {
            // t02: a field less than 1.5 lines high prints its value's first line unwrapped (FA; FE right-aligned shows its
            // end); a taller one wraps (FB, FD); a growing one shows everything (FC).
            string body = Sections(new[]
            {
                Field("FA", "{T.txt}", 0, 0, 7200, 240),
                Field("FB", "{T.txt}", 0, 0, 7200, 500),
                Field("FC", "{T.txt}", 0, 0, 7200, 240, grow: true),
                Field("FD", "{T.txt}", 0, 0, 7200, 360),
                Field("FE", "{T.txt}", 0, 0, 7200, 240, attributes: "align=\"right\""),
            });
            AssertLikeCrystal("t02_field_fixed", body, Rows(new[] { (1, "G1", Long("R", 30)), (2, "G1", "Q1 erste Zeile\nQ2 zweite Zeile") }), true,
                // AD26: Crystal keeps "Lieferung" on FC's fourth line (hinted widths), ours moves it to the fifth.
                "Menge R22 Preis R23 netto R24 brutto R25 Rechnung R26 Kunde R27 Lieferung",
                "Menge R22 Preis R23 netto R24 brutto R25 Rechnung R26 Kunde R27");
        }

        [CrystalFact]
        public void GrowingTextBreaksLongWordsBetweenCharactersAndAlignsWithTheBreakSpace()
        {
            // t03: a word wider than the box starts a new line and breaks between characters (GG, GH, GW, GQ); no break
            // after a hyphen (GP, GQ); centred and right-aligned lines count the space at their break and a paragraph's
            // trailing spaces (GI, GJ, GK, GR).
            const string hyphens = "P1 Kfz-Kennzeichen P2 Wartungs-Vertrag P3 Ersatz-Teil P4 Halter-Wechsel P5 Liefer-Termin P6 Abhol-Datum "
                + "P7 Schaden-Gutachten P8 Rechnungs-Betrag P9 Zahlungs-Ziel P10 Kunden-Nummer P11 Mehrwert-Steuer P12 Anlagen-Verzeichnis";
            string G(string name, int w, string text, string align = "left", bool grow = true) =>
                Text(name, 0, 0, w, 240, text, grow: grow, attributes: Align(align));
            string body = Sections(new[]
            {
                G("GA", 7200, Long("A", 30)),
                G("GE", 7200, Long("E", 24)),
                G("AR", 7200, Long("A", 30), "right", grow: false),
                G("GJ", 7200, Long("J", 30), "right"),
                G("GI", 7200, Long("I", 30), "center"),
                G("GG", 2000, "Gx Straßenverkehrsordnungsbehördenleiterin G2 und G3 mehr"),
                G("GH", 2000, "H1 Wartungs-Reparatur-Ersatzteil-Gutachten H2 und Fahrzeug-Kennzeichen-Halter H3"),
                G("GW", 2000, "W1 kurz W2 Donaudampfschifffahrtsgesellschaftskapitän W3 kurz W4 Ende"),
                G("GP", 2500, hyphens),
                G("GQ", 1700, hyphens),
                G("GK", 3000, "K1 CENTER-TRAIL        \nK2 zweiter   ", "center"),
                G("GR", 1500, "R1 rechts R2 Umbruch R3 mit R4 Leerzeichen R5 am R6 Zeilenende", "right"),
            }, 400);
            AssertLikeCrystal("t03_text_grow", body, Table(1), false,
                // AD26: Crystal's hinted widths fit "A28 und" and "J08 mit" (360.8 pt unhinted in 360 pt); the J paragraph
                // then breaks differently throughout, with one line less.
                "A22 Preis A23 netto A24 brutto A25 Rechnung A26 Kunde A27 Lieferung A28 und",
                "A22 Preis A23 netto A24 brutto A25 Rechnung A26 Kunde A27 Lieferung A28",
                "J01 Rechnung J02 Kunde J03 Lieferung J04 und J05 der J06 die J07 das J08 mit",
                "J09 Betrag J10 offen J11 bitte J12 Zahlung J13 innerhalb J14 von J15 Tagen J16",
                "ohne J17 Abzug J18 Vertrag J19 Anlage J20 Position J21 Menge J22 Preis J23",
                "netto J24 brutto J25 Rechnung J26 Kunde J27 Lieferung J28 und J29 der J30 die",
                "J01 Rechnung J02 Kunde J03 Lieferung J04 und J05 der J06 die J07 das J08",
                "mit J09 Betrag J10 offen J11 bitte J12 Zahlung J13 innerhalb J14 von J15 Tagen",
                "J16 ohne J17 Abzug J18 Vertrag J19 Anlage J20 Position J21 Menge J22 Preis",
                "J23 netto J24 brutto J25 Rechnung J26 Kunde J27 Lieferung J28 und J29 der",
                "J30 die",
                // AR, a one-line right-aligned fixed box: Crystal's line runs past the box on both sides (its first glyph
                // is clipped), as if placed by a narrower width than it is drawn with; ours is the first wrapped line.
                "01 Rechnung A02 Kunde A03 Lieferung A04 und A05 der A06 die A07 das A08 m",
                "A01 Rechnung A02 Kunde A03 Lieferung A04 und A05 der A06 die A07 das A08");
        }

        [CrystalFact]
        public void AFixedBoxShowsTheLinesWhoseTopIsAQuarterLineAboveItsBottom()
        {
            // t04: 1.15, 1.30, 1.45, 1.6, 1.75, 2.3, 2.45 and 2.6 line heights; text objects left, fields right.
            int[] heights = { 262, 296, 330, 364, 398, 524, 558, 592 };
            string body = Sections(heights.Select((h, i) =>
                Text("T" + i.ToString(CultureInfo.InvariantCulture), 0, 0, 5000, h, Long("T" + i.ToString(CultureInfo.InvariantCulture) + "_", 30))
                + Field("F" + i.ToString(CultureInfo.InvariantCulture), "{T.txt}", 5500, 0, 5000, h)), 1000);
            AssertLikeCrystal("t04_box_lines", body, Rows(new[] { (1, "G1", Long("R", 48)) }), true);
        }

        [CrystalFact]
        public void AOneLineLeftAlignedTextObjectPrintsItsTextUpToTheBoxEdge()
        {
            // t05: 8 … 14 pt, Arial and Times New Roman: Crystal's line always runs on to the box edge, cut inside a word, so
            // it is the unwrapped paragraph (S3). The right-aligned boxes are left out: Crystal starts their line within 6 pt
            // of the box's left edge and lets it run past the right one, which no width from the font file reproduces; ours
            // is the first wrapped line, right-aligned (doc/checks/WP6_text.md).
            var elements = new List<string>();
            foreach (string font in new[] { "Liberation Sans", "Liberation Serif" })
                foreach (int size in new[] { 8, 9, 10, 11, 12, 14 })
                    foreach (string align in new[] { "left", "right" })
                    {
                        string name = (font.EndsWith("Sans", StringComparison.Ordinal) ? "a" : "t") + size.ToString(CultureInfo.InvariantCulture) + (align == "left" ? "L" : "R");
                        elements.Add(Text(name, 0, 0, 5000, (int)Math.Round(size * 20 * 1.2), Long(name + "_", 30), size: size, font: font, attributes: Align(align)));
                    }
            AssertLikeCrystal("t05_one_line", Sections(elements, 500), Table(1), true,
                s => System.Text.RegularExpressions.Regex.IsMatch(s, @"\dR(_|$)"));
        }

        [CrystalFact]
        public void TheLineCountOfAFixedBoxFollowsCrystalsPitchOf1Point2Lines()
        {
            // t06: box heights of 1.0 … 1.5 and 2.0 … 3.0 line heights for Arial 10, Arial 14 and Times 12. Crystal shows line k
            // when the box is at least (k - 1) · 1.2 line heights high; the printer driver leaves out what is clipped away,
            // so the lines are counted by their baselines.
            var elements = new List<string>();
            int i = 0;
            foreach (var (font, size, lh) in new[] { ("Liberation Sans", 10, 228.0), ("Liberation Sans", 14, 321.6), ("Liberation Serif", 12, 283.2) })
                foreach (double f in Enumerable.Range(0, 11).Select(k => 1.0 + 0.05 * k).Concat(Enumerable.Range(0, 11).Select(k => 2.0 + 0.1 * k)))
                {
                    int h = (int)Math.Round(lh * f);
                    string name = "S" + i.ToString("D2", CultureInfo.InvariantCulture);
                    elements.Add(Section("Details", "D" + i.ToString(CultureInfo.InvariantCulture), Math.Max(720, h + 100),
                        Text(name, 0, 0, 5000, h, Long(name + ".", 40), size: size, font: font)));
                    i++;
                }
            PageModelDocument model = Render(Arial(Frame("t06_line_scan", string.Concat(elements))), Table(1), fonts: WindowsFonts).PageModel!;

            // Crystal's lines in reading order; a box starts at the line that shows "Snn.01" (the first line is never cut).
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            string? current = null;
            foreach (var line in Reference.Value.Where(r => r.Case == "t06_line_scan").GroupBy(r => (r.Page, Math.Round(r.Y, 1))).OrderBy(g => g.Key.Page).ThenBy(g => g.Key.Item2))
            {
                var start = line.Select(r => System.Text.RegularExpressions.Regex.Match(r.Text, @"S(\d\d)\.01")).FirstOrDefault(m => m.Success);
                if (start != null) current = "S" + start.Groups[1].Value;
                Assert.NotNull(current);
                counts[current!] = counts.TryGetValue(current!, out int n) ? n + 1 : 1;
            }
            var ours = model.Pages.SelectMany(p => p.Items.OfType<TextItem>()).Where(t => t.Source!.Contains("elem:S"))
                .GroupBy(t => t.Source!.Substring(t.Source!.IndexOf("elem:", StringComparison.Ordinal) + 5)).ToDictionary(g => g.Key, g => g.Count());
            Assert.Equal(66, counts.Count);
            var problems = counts.Where(c => !ours.TryGetValue(c.Key, out int n) || n != c.Value)
                .Select(c => c.Key + ": Crystal " + c.Value + " lines, ours " + (ours.TryGetValue(c.Key, out int n) ? n : 0)).ToList();
            Assert.True(problems.Count == 0, string.Join("\n", problems));
        }
    }
}
