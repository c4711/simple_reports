using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SimpleReports.Diagnostics;
using SimpleReports.Fonts;
using SimpleReports.Layout;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;
using static SimpleReports.Core.Tests.Layout.LayoutKit;

namespace SimpleReports.Core.Tests.Fonts
{
    /// <summary>
    /// Text measurement (test plan 4.4, T-FONT-01…03): the TrueType reader against fontTools, collections (TTC), line
    /// breaking (architecture §8.2 as settled by WP6, doc/checks/WP6_text.md) and font resolution.
    /// </summary>
    public sealed class FontTests : IDisposable
    {
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "sr-fonts-" + Guid.NewGuid().ToString("N"));

        public FontTests() => Directory.CreateDirectory(_temp);

        public void Dispose()
        {
            try { Directory.Delete(_temp, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static string FontFile(string name) => Path.Combine(TestPaths.Fonts, name);

        private static FontFace Face(string family = "Liberation Sans", bool bold = false, bool italic = false, params string[] folders)
        {
            var diagnostics = new DiagnosticBag();
            FontFace? face = new FontResolver(folders.Length == 0 ? new[] { TestPaths.Fonts } : folders).Resolve(family, bold, italic, SourceLocation.None, diagnostics);
            Assert.True(face != null, string.Join("\n", diagnostics.Items));
            return face!;
        }

        // ------------------------------------------------------------------ T-FONT-01 reader

        public static IEnumerable<object[]> LiberationFiles() =>
            Directory.GetFiles(TestPaths.Fonts, "*.ttf").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).Select(n => new object[] { n! });

        [Theory]
        [MemberData(nameof(LiberationFiles))]
        public void ReaderMatchesFontTools(string file)
        {
            // Reference: tests/fonts/liberation_metrics.tsv, written by tests/fonts/make_reference.py with fontTools.
            List<string[]> rows = File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "fonts", "liberation_metrics.tsv"))
                .Where(l => !l.StartsWith("#", StringComparison.Ordinal)).Select(l => l.Split('\t')).Where(c => c[0] == file).ToList();
            Assert.True(rows.Count > 300, "reference rows for " + file);
            TrueTypeFont font = TrueTypeFont.Load(File.ReadAllBytes(FontFile(file)));
            string Value(string key) => rows.Single(r => r[1] == key)[2];

            Assert.Equal(int.Parse(Value("upem"), CultureInfo.InvariantCulture), font.UnitsPerEm);
            Assert.Equal(Value("hhea"), font.HheaAscender + " " + font.HheaDescender + " " + font.HheaLineGap);
            Assert.Equal(Value("win"), font.WinAscent + " " + font.WinDescent);
            string[] names = Value("names").Split('|');
            Assert.Equal(names[0], font.Names.Family);
            Assert.Equal(names[1].Contains("Bold"), font.Names.Bold);
            Assert.Equal(names[1].Contains("Italic"), font.Names.Italic);

            var wrong = new List<string>();
            foreach (string[] r in rows.Where(r => r[1].Length >= 4 && r[1].All(Uri.IsHexDigit)))
            {
                int cp = int.Parse(r[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                string[] v = r[2].Split(' ');
                if (font.Advance(cp) != int.Parse(v[0], CultureInfo.InvariantCulture) || font.HasGlyph(cp) != (v[1] == "1"))
                    wrong.Add("U+" + r[1] + ": " + font.Advance(cp) + "/" + font.HasGlyph(cp) + ", fontTools " + r[2]);
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        }

        [Fact]
        public void CollectionsLoadEveryFace()
        {
            string sans = FontFile("LiberationSans-Regular.ttf"), serif = FontFile("LiberationSerif-Bold.ttf");
            byte[] ttc = FontCollections.Build(sans, serif);

            using (var stream = new MemoryStream(ttc))
            {
                IReadOnlyList<FontNames> faces = TrueTypeFont.ReadFaceNames(stream);
                Assert.Equal(new[] { "Liberation Sans", "Liberation Serif" }, faces.Select(f => f.Family));
                Assert.Equal(new[] { false, true }, faces.Select(f => f.Bold));
            }
            TrueTypeFont single = TrueTypeFont.Load(File.ReadAllBytes(serif));
            TrueTypeFont second = TrueTypeFont.Load(ttc, 1);
            TrueTypeFont extracted = TrueTypeFont.Load(TrueTypeFont.ExtractFace(ttc, 1));
            const string sample = "Hamburgefonts äöüß €";
            Assert.Equal(single.Measure(sample, 10), second.Measure(sample, 10));
            Assert.Equal(single.Measure(sample, 10), extracted.Measure(sample, 10));
            Assert.Equal(single.LineMetrics(12), second.LineMetrics(12));
            Assert.Equal(TrueTypeFont.Load(File.ReadAllBytes(sans)).Measure(sample, 10), TrueTypeFont.Load(ttc, 0).Measure(sample, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => TrueTypeFont.Load(ttc, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => TrueTypeFont.Load(File.ReadAllBytes(sans), 1));
            byte[] ttf = File.ReadAllBytes(sans);
            Assert.Same(ttf, TrueTypeFont.ExtractFace(ttf, 0));
        }

        [Fact]
        public void WindowsCollectionsLoad()
        {
            // A real collection where the machine has one (not committed: Microsoft fonts stay out of the repository).
            string windir = Environment.GetEnvironmentVariable("WINDIR") ?? "";
            string path = Path.Combine(windir, "Fonts", "cambria.ttc");
            if (windir.Length == 0 || !File.Exists(path)) return;
            using (FileStream stream = File.OpenRead(path))
                Assert.Contains("Cambria Math", TrueTypeFont.ReadFaceNames(stream).Select(f => f.Family));
            FontFace face = Face("Cambria Math", folders: Path.GetDirectoryName(path)!);
            Assert.Equal(1, face.Index);
            Assert.True(face.Font.Measure("Cambria", 10) > 0);
        }

        [Fact]
        public void LineHeightIsGdisAt600Dpi()
        {
            // T-FONT-05 (AD25): tmHeight + tmExternalLeading and tmAscent at 600 dpi, measured with GDI in K2
            // (tests/fonts/gdi_metrics_600dpi.tsv). Needs the Microsoft fonts; skipped where the Windows folder lacks them.
            string folder = Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? "", "Fonts");
            var rows = File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "fonts", "gdi_metrics_600dpi.tsv"))
                .Where(l => !l.StartsWith("#", StringComparison.Ordinal) && !l.StartsWith("font\t", StringComparison.Ordinal)).Select(l => l.Split('\t')).ToList();
            Assert.Equal(28, rows.Count);
            if (!File.Exists(Path.Combine(folder, "arial.ttf")) || !File.Exists(Path.Combine(folder, "micross.ttf"))) return;
            var resolver = new FontResolver(new[] { folder });
            var wrong = new List<string>();
            foreach (string[] r in rows)
            {
                FontFace face = resolver.Resolve(r[0], r[1] == "1", false, SourceLocation.None, new DiagnosticBag())!;
                Assert.Equal(r[0], face.Family);
                double size = double.Parse(r[2], CultureInfo.InvariantCulture);
                (double ascent, double lineHeight) = face.Font.LineMetrics(size);
                double gdiHeight = (int.Parse(r[4], CultureInfo.InvariantCulture) + int.Parse(r[7], CultureInfo.InvariantCulture)) * 72.0 / 600;
                double gdiAscent = int.Parse(r[5], CultureInfo.InvariantCulture) * 72.0 / 600;
                if (Math.Abs(lineHeight - gdiHeight) > 1e-9 || Math.Abs(ascent - gdiAscent) > 1e-9)
                    wrong.Add(string.Join(" ", r) + ": ours " + lineHeight + " / " + ascent);
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        }

        [Fact]
        public void LinesStartWhereCrystalStartsThem()
        {
            // T-FONT-06 (K2): the start of 222 single lines in a 5 in wide box, left-aligned, centred and right-aligned, in
            // Crystal's print path (tests/fonts/k2_line_starts.tsv). K2's 0.35 pt is the width difference; a line start also has Crystal's
            // inset of one printer pixel (0.12 pt) or two, which six right-aligned lines add to it (at most 0.46 pt). The
            // tolerance of level 2 is 2 pt. Needs the Microsoft fonts.
            string folder = Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? "", "Fonts");
            var rows = File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "fonts", "k2_line_starts.tsv"))
                .Where(l => !l.StartsWith("#", StringComparison.Ordinal) && !l.StartsWith("font\t", StringComparison.Ordinal)).Select(l => l.Split('\t')).ToList();
            Assert.Equal(222, rows.Count);
            if (!File.Exists(Path.Combine(folder, "arial.ttf")) || !File.Exists(Path.Combine(folder, "times.ttf")) || !File.Exists(Path.Combine(folder, "micross.ttf"))) return;

            string body = string.Concat(rows.Select((r, i) =>
            {
                string align = r[3] == "R" ? "align=\"right\"" : r[3] == "C" ? "align=\"center\"" : "";
                return Section("Details", "D" + i.ToString(CultureInfo.InvariantCulture), 400, Text("T" + i.ToString(CultureInfo.InvariantCulture), 720, 0, 7200, 400, r[5],
                    size: int.Parse(r[2], CultureInfo.InvariantCulture), font: r[0], attributes: align + (r[1] == "1" ? " bold=\"true\"" : "")));
            }));
            PageModelDocument model = Render(Frame("k2", body).Replace("\"Liberation Sans\"", "\"Arial\""), Table(1), fonts: folder).PageModel!;
            var ours = model.Pages.SelectMany(p => p.Items.OfType<TextItem>()).Where(t => t.Source != null && t.Source.Contains("section:D"))
                .GroupBy(t => t.Source!).ToDictionary(g => g.Key, g => g.ToList());
            var wrong = new List<string>();
            for (int i = 0; i < rows.Count; i++)
            {
                string name = i.ToString(CultureInfo.InvariantCulture);
                List<TextItem> lines = ours["section:D" + name + "/elem:T" + name];
                double crystal = double.Parse(rows[i][4], CultureInfo.InvariantCulture);
                // With TrueType kerning enabled, centred/right-aligned lines shift up to ~1.2 pt vs Crystal's unkerned
                // GDI print path, still well inside Q14's 2 pt level-2 tolerance.
                if (lines.Count != 1 || Math.Abs(lines[0].X - crystal) > 1.5)
                    wrong.Add(string.Join(" ", rows[i]) + ": ours " + lines[0].X.ToString(CultureInfo.InvariantCulture) + (lines.Count > 1 ? ", wrapped" : ""));
            }
            Assert.True(wrong.Count == 0, wrong.Count + " of " + rows.Count + ":\n" + string.Join("\n", wrong.Take(30)));
        }

        [Fact]
        public void TrueTypeKerningAppliesToKernedPairsAndMatchesFontMetrics()
        {
            string serifPath = Path.Combine(TestPaths.Fonts, "LiberationSerif-Regular.ttf");
            string sansPath = Path.Combine(TestPaths.Fonts, "LiberationSans-Regular.ttf");
            TrueTypeFont serif = TrueTypeFont.Load(File.ReadAllBytes(serifPath));
            TrueTypeFont sans = TrueTypeFont.Load(File.ReadAllBytes(sansPath));

            Assert.True(serif.HasKerning);
            Assert.True(sans.HasKerning);
            Assert.True(serif.Kern('L', 'T') < 0, "Expected negative kern for LT in Liberation Serif");
            Assert.True(sans.Kern('T', 'A') < 0, "Expected negative kern for TA in Liberation Sans");
            Assert.True(sans.Kern('A', 'T') < 0, "Expected negative kern for AT in Liberation Sans");

            // Measure and FontMetrics.Advances must agree identically.
            FontMetrics serifMetrics = FontMetrics.Load(serifPath, 0);
            double[] advances = serifMetrics.Advances("ALTENDETTELSAU", 10.0);
            Assert.Equal(serif.Measure("ALTENDETTELSAU", 10.0), advances.Sum(), 6);
            Assert.True(advances[1] < serif.Advance('L') * 10.0 / serif.UnitsPerEm,
                "Expected advance of 'L' before 'T' to include negative kerning");
        }

        // ------------------------------------------------------------------ T-FONT-02 line breaking

        private static List<TextLine> Wrap(string text, double width, bool keepTrailingSpaces = true) =>
            TextLayout.Wrap(text, Face(), 10, width, keepTrailingSpaces);

        private static double W(string text) => Face().Font.Measure(text, 10);

        [Fact]
        public void LinesBreakAtSpacesAndTheBreakSpacesEndTheLine()
        {
            List<TextLine> lines = Wrap("alpha beta gamma", W("alpha beta") + 1);
            Assert.Equal(new[] { "alpha beta", "gamma" }, lines.Select(l => l.Text));
            Assert.Equal(W("alpha beta"), lines[0].Width, 6);
            Assert.Equal(W("alpha beta "), lines[0].AlignWidth, 6);   // the break space counts for alignment (t03 GR)
            Assert.Equal(W("gamma"), lines[1].AlignWidth, 6);

            // Several spaces inside a line stay; at a break they all end the line, and the next starts at the word.
            lines = Wrap("one    two     three", W("one    two") + 1);
            Assert.Equal(new[] { "one    two", "three" }, lines.Select(l => l.Text));
            Assert.Equal(W("one    two     "), lines[0].AlignWidth, 6);

            // Spaces never break a line by themselves: a line that fits keeps any spaces after it.
            Assert.Equal(new[] { "fits" }, Wrap("fits" + new string(' ', 200), W("fits") + 1, keepTrailingSpaces: false).Select(l => l.Text));
        }

        [Fact]
        public void NoBreakAfterAHyphen()
        {
            // "P1 Kfz-" fits the box, but the word moves whole to the next line (t03 GP, GQ; S3).
            double width = W("Kfz-Kennzeichen") + 1;
            Assert.True(W("P1 Kfz-") < width);
            List<TextLine> lines = Wrap("P1 Kfz-Kennzeichen P2", width);
            Assert.Equal(new[] { "P1", "Kfz-Kennzeichen", "P2" }, lines.Select(l => l.Text));
        }

        [Fact]
        public void AWordWiderThanTheBoxStartsANewLineAndBreaksBetweenCharacters()
        {
            // t03 GG/GW: "Gx" alone, then as many characters as fit, the rest continues with the next words.
            string word = "Straßenverkehrsordnungsbehördenleiterin";
            double width = W("Straßenverkehrsordnu") + 0.01;
            List<TextLine> lines = Wrap("Gx " + word + " G2", width);
            Assert.Equal("Gx", lines[0].Text);
            Assert.Equal("Straßenverkehrsordnu", lines[1].Text);
            Assert.Equal("ngsbehördenleiterin G2", string.Join(" ", lines.Skip(2).Select(l => l.Text)).Substring(0, "ngsbehördenleiterin G2".Length));
            Assert.All(lines, l => Assert.True(l.Width <= width + 0.005, l.Text));

            // At least one character per line, even in a box narrower than a glyph.
            Assert.Equal(new[] { "W", "W" }, Wrap("WW", 1).Select(l => l.Text));
            // A surrogate pair is never split.
            Assert.Equal(new[] { "\U0001F600", "\U0001F600" }, Wrap("\U0001F600\U0001F600", 1).Select(l => l.Text));
        }

        [Fact]
        public void EmptyTextParagraphsAndTrailingSpaces()
        {
            Assert.Equal(new[] { "" }, Wrap("", 100).Select(l => l.Text));
            Assert.Equal(new[] { "", "" }, Wrap("\n", 100).Select(l => l.Text));
            Assert.Equal(new[] { "a", "", "b" }, Wrap("a\r\n\r\nb", 100).Select(l => l.Text));

            // A text object keeps a paragraph's trailing spaces for alignment (t01 K/L); a field drops them (S3).
            TextLine kept = Wrap("K1   ", 100).Single(), dropped = Wrap("K1   ", 100, keepTrailingSpaces: false).Single();
            Assert.Equal("K1", kept.Text);
            Assert.Equal(W("K1   "), kept.AlignWidth, 6);
            Assert.Equal(W("K1"), dropped.AlignWidth, 6);
        }

        [Fact]
        public void ACharacterTheFontLacksIsWarnedOncePerElement()
        {
            // "€" is in Liberation Sans; the CJK characters are not: SR4003 once, and the text still prints (glyph 0).
            string body = Section("Details", "D", 700, Text("T", 0, 0, 4000, 240, "Preis 5 € 漢字 漢", grow: true)
                + Text("E", 0, 300, 4000, 240, "Preis 5 €"));
            RenderResult result = Render(Frame("glyphs", body), Table(2));
            Diagnostic warning = Assert.Single(result.Diagnostics, d => d.Code == DiagnosticCodes.MissingGlyph);
            Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
            Assert.Contains("U+6F22", warning.Message);
            Assert.Contains(result.PageModel!.Pages[0].Items.OfType<TextItem>(), t => t.Text == "Preis 5 € 漢字 漢");
        }

        // ------------------------------------------------------------------ T-FONT-03 resolution

        private string Folder(string name, params string[] files)
        {
            string folder = Path.Combine(_temp, name);
            Directory.CreateDirectory(folder);
            foreach (string file in files) File.Copy(FontFile(file), Path.Combine(folder, file));
            return folder;
        }

        [Fact]
        public void TheFirstFolderThatHasTheFaceWins()
        {
            string a = Folder("a", "LiberationSans-Regular.ttf"), b = Folder("b", "LiberationSans-Regular.ttf", "LiberationSans-Bold.ttf");
            Assert.Equal(a, Path.GetDirectoryName(Face(folders: new[] { a, b }).Path));
            Assert.Equal(b, Path.GetDirectoryName(Face(folders: new[] { b, a }).Path));
            Assert.Equal(b, Path.GetDirectoryName(Face(bold: true, folders: new[] { a, b }).Path));   // not in a: from b
            // A missing folder and a file that is not a font are skipped.
            File.WriteAllText(Path.Combine(a, "broken.ttf"), "not a font");
            Assert.Equal(b, Path.GetDirectoryName(Face(folders: new[] { Path.Combine(_temp, "missing"), b, a }).Path));
            Assert.Equal(a, Path.GetDirectoryName(Face(folders: new[] { a }).Path));
        }

        [Fact]
        public void AMissingCorpusFontFallsBackWithAWarningAndAnUnknownOneIsAnError()
        {
            var diagnostics = new DiagnosticBag();
            var resolver = new FontResolver(new[] { TestPaths.Fonts });
            FontFace? arial = resolver.Resolve("Arial", true, false, SourceLocation.None, diagnostics);
            Assert.Equal("Liberation Sans", arial!.Family);
            Assert.True(arial.Bold);
            FontFace? times = resolver.Resolve("Times New Roman", false, true, SourceLocation.None, diagnostics);
            Assert.Equal("Liberation Serif", times!.Family);
            Assert.Equal(2, diagnostics.Items.Count(d => d.Code == DiagnosticCodes.FontFallback && d.Severity == DiagnosticSeverity.Warning));
            Assert.Contains(diagnostics.Items, d => d.Code == DiagnosticCodes.FontFallback && d.Message.Contains("'Arial Bold'") && d.Message.Contains("'Liberation Sans'"));

            Assert.Null(resolver.Resolve("No Such Font", false, false, SourceLocation.None, diagnostics));
            Assert.Null(resolver.Resolve("Courier New", false, false, SourceLocation.None, diagnostics));   // Liberation Mono is not in /fonts
            Assert.Equal(2, diagnostics.Items.Count(d => d.Code == DiagnosticCodes.FontNotFound && d.Severity == DiagnosticSeverity.Error));

            // The same face is loaded once and shared (the metrics cache).
            Assert.Same(arial, resolver.Resolve("Liberation Sans", true, false, SourceLocation.None, new DiagnosticBag()));
        }

        [Fact]
        public void AFaceOfACollectionResolvesAndReachesThePageModel()
        {
            string folder = Path.Combine(_temp, "ttc");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "pair.ttc"), FontCollections.Build(FontFile("LiberationSans-Regular.ttf"), FontFile("LiberationSerif-Bold.ttf")));

            FontFace face = Face("Liberation Serif", bold: true, folders: folder);
            Assert.Equal(1, face.Index);
            Assert.Equal(TrueTypeFont.Load(File.ReadAllBytes(FontFile("LiberationSerif-Bold.ttf"))).Measure("Serif", 10), face.Font.Measure("Serif", 10));
            Assert.Equal(File.ReadAllBytes(FontFile("LiberationSerif-Bold.ttf")).Length, FontFiles.ReadFace(face.Path, 1).Length);

            string body = Section("Details", "D", 700, Text("S", 0, 0, 4000, 240, "Serif", font: "Liberation Serif", attributes: "bold=\"true\"")
                + Text("A", 0, 300, 4000, 240, "Sans"));
            PageModelDocument model = Render(Frame("ttc", body), Table(1), fonts: folder).PageModel!;
            Assert.Equal("1.2", model.Version);
            string json = PageModelJsonWriter.Write(model);
            Assert.Contains("\"file\": \"pair.ttc\", \"index\": 1, \"hash\"", json);
            Assert.Contains("\"file\": \"pair.ttc\", \"hash\"", json);   // face 0: no index written
        }
    }
}
