// Throw-away checker for K1: reads PDFs with PdfPig and compares text positions with the expected list.
// Usage: K1.Check <pdf> [<pdf> ...]   (each <pdf> needs <pdf>.expected.txt next to it,
//                                      except files in par*/ which use the expected file of the run they mimic)
using System.Globalization;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

int failures = 0;
foreach (var pdfPath in args)
{
    string exp = pdfPath + ".expected.txt";
    if (!File.Exists(exp)) { Console.WriteLine($"{pdfPath}: no expected file, skipped"); continue; }
    var expected = File.ReadAllLines(exp, Encoding.UTF8).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();

    using var doc = PdfDocument.Open(pdfPath);
    var page = doc.GetPage(1);
    var letters = page.Letters.ToList();
    double h = page.Height;

    double maxDx = 0, maxDy = 0;
    int found = 0;
    var fontsSeen = new SortedSet<string>();
    foreach (var e in expected)
    {
        string text = e[0];
        double x = double.Parse(e[1], CultureInfo.InvariantCulture);
        double baseline = double.Parse(e[2], CultureInfo.InvariantCulture);
        // find a start letter at the expected position, then check the following letters spell the text
        bool ok = false;
        for (int i = 0; i < letters.Count && !ok; i++)
        {
            var l = letters[i];
            double dx = Math.Abs(l.StartBaseLine.X - x);
            double dy = Math.Abs((h - l.StartBaseLine.Y) - baseline);
            if (dx > 0.5 || dy > 0.5) continue;
            var sb = new StringBuilder();
            for (int j = i; j < letters.Count && sb.Length < text.Length; j++) sb.Append(letters[j].Value);
            if (sb.ToString() != text) continue;
            ok = true;
            found++;
            maxDx = Math.Max(maxDx, dx);
            maxDy = Math.Max(maxDy, dy);
            fontsSeen.Add(l.FontName);
        }
        if (!ok) { failures++; Console.WriteLine($"{pdfPath}: NOT FOUND: {text}"); }
    }

    // embedding and subsetting: every font program present (FontFile2) and subset-tagged
    string raw = Encoding.Latin1.GetString(File.ReadAllBytes(pdfPath));
    int fontFiles = System.Text.RegularExpressions.Regex.Matches(raw, "/FontFile2 ").Count;
    var baseFonts = System.Text.RegularExpressions.Regex.Matches(raw, @"/BaseFont/([^/\s>\[]+)")
        .Select(m => m.Groups[1].Value).Distinct().ToList();
    bool allSubset = baseFonts.All(b => System.Text.RegularExpressions.Regex.IsMatch(b, "^[A-Z]{6}\\+"));
    int images = page.GetImages().Count();

    bool pass = found == expected.Count && maxDx <= 0.1 && maxDy <= 0.1 && allSubset && fontFiles == baseFonts.Count && images == 3;
    if (!pass) failures++;
    Console.WriteLine($"{Path.GetFileName(pdfPath)}: lines {found}/{expected.Count}, max dx {maxDx:F4} pt, max dy {maxDy:F4} pt, " +
                      $"fonts embedded {fontFiles}/{baseFonts.Count}, subset {allSubset}, images {images} -> {(pass ? "PASS" : "FAIL")}");
    Console.WriteLine("   fonts: " + string.Join(", ", baseFonts));
}
return failures == 0 ? 0 : 1;
