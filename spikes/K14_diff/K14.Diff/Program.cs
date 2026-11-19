// Throw-away prototype for check K14: can `sr diff` align the text of a Crystal print-path PDF with our runs?
//   K14.Diff stats <pdf...>                     how the PDF carries text: letters, spaces, order, baselines, gaps
//   K14.Diff runs <pdf> <out.tsv>               build runs from the PDF itself (for self-tests): baseline clusters split at gaps
//   K14.Diff diff <pdf> <runs.tsv> [report.tsv] level 2: match every expected run to the PDF's letters and score it
// runs.tsv: page, align (L|C|R), anchorX (pt), baseline (pt from top), size (pt), text
// Level 2 (spec §8.3, Q14): a run passes when its content is found with |dx| <= 2 pt at its alignment anchor and
// |dy| <= 1 line (1.2 * size); the score is passed / all runs. Content is compared with whitespace removed.
using System.Globalization;
using System.Text;
using UglyToad.PdfPig;

static class Program
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    sealed record L(char C, double X0, double X1, double Y, double Size);
    sealed record Run(int Page, char Align, double Anchor, double Y, double Size, string Text);

    static int Main(string[] a)
    {
        switch (a[0])
        {
            case "stats": Stats(a.Skip(1)); return 0;
            case "runs": WriteRuns(a[1], a[2]); return 0;
            case "diff": return Diff(a[1], a[2], a.Length > 3 ? a[3] : null);
            case "images": Images(a[1]); return 0;
        }
        return 2;
    }

    // letters of a page, with spaces as letters if the PDF has them; y measured from the top
    static List<List<L>> Pages(string pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        var res = new List<List<L>>();
        foreach (var p in doc.GetPages())
            res.Add(p.Letters.Where(l => l.Value.Length > 0)
                .Select(l => new L(l.Value[0], l.StartBaseLine.X, l.EndBaseLine.X, p.Height - l.StartBaseLine.Y, l.PointSize)).ToList());
        return res;
    }

    // letters grouped by baseline (0.6 pt tolerance), each group sorted by x
    static List<List<L>> Baselines(List<L> letters)
    {
        var groups = new List<List<L>>();
        foreach (var l in letters.OrderBy(l => l.Y))
        {
            if (groups.Count > 0 && Math.Abs(groups[^1][0].Y - l.Y) <= 0.6) groups[^1].Add(l);
            else groups.Add(new List<L> { l });
        }
        return groups.Select(g => g.OrderBy(l => l.X0).ToList()).ToList();
    }

    static void Stats(IEnumerable<string> pdfs)
    {
        foreach (var f in pdfs)
        {
            var pages = Pages(f);
            int letters = 0, spaces = 0, outOfOrder = 0, lines = 0, gaps = 0, nonAscii = 0, replacement = 0;
            foreach (var pg in pages)
            {
                letters += pg.Count; spaces += pg.Count(l => l.C == ' ');
                nonAscii += pg.Count(l => l.C > 127); replacement += pg.Count(l => l.C == '�' || char.IsControl(l.C));
                // content-stream order vs reading order on each baseline
                for (int i = 1; i < pg.Count; i++)
                    if (Math.Abs(pg[i].Y - pg[i - 1].Y) <= 0.6 && pg[i].X0 < pg[i - 1].X0 - 0.5) outOfOrder++;
                foreach (var b in Baselines(pg))
                {
                    lines++;
                    for (int i = 1; i < b.Count; i++)
                        if (b[i].X0 - b[i - 1].X1 > 1.5 * b[i].Size) gaps++;   // a gap wider than 1.5 em: two objects on one baseline
                }
            }
            Console.WriteLine($"{Path.GetFileName(f)}: pages {pages.Count}, letters {letters}, spaces {spaces}, non-ASCII {nonAscii}, " +
                              $"unmapped {replacement}, baselines {lines}, wide gaps {gaps}, letters out of x order {outOfOrder}");
        }
    }

    static void WriteRuns(string pdf, string outTsv)
    {
        var sb = new StringBuilder("page\talign\tanchor\tbaseline\tsize\ttext\n");
        var pages = Pages(pdf);
        for (int p = 0; p < pages.Count; p++)
            foreach (var b in Baselines(pages[p]))
            {
                var run = new List<L> { b[0] };
                void Flush()
                {
                    string t = new string(run.Select(l => l.C).ToArray()).Trim();
                    if (t.Length > 0) sb.Append($"{p + 1}\tL\t{run.First(l => l.C != ' ').X0.ToString("F3", Inv)}\t{run[0].Y.ToString("F3", Inv)}\t{run[0].Size.ToString("F2", Inv)}\t{t}\n");
                }
                for (int i = 1; i < b.Count; i++)
                {
                    if (b[i].X0 - b[i - 1].X1 > 1.5 * b[i].Size) { Flush(); run = new List<L>(); }
                    run.Add(b[i]);
                }
                Flush();
            }
        File.WriteAllText(outTsv, sb.ToString(), new UTF8Encoding(false));
    }

    static string Norm(string s) => new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray());

    static int Diff(string pdf, string runsTsv, string reportTsv)
    {
        var pages = Pages(pdf);
        var runs = File.ReadAllLines(runsTsv, Encoding.UTF8).Skip(1).Where(l => l.Length > 0).Select(l => l.Split('\t'))
            .Select(c => new Run(int.Parse(c[0]), c[1][0], double.Parse(c[2], Inv), double.Parse(c[3], Inv), double.Parse(c[4], Inv), c[5])).ToList();
        // per page: baselines, each with its letters without spaces, and a "used" flag per letter
        var lines = pages.Select(pg => Baselines(pg).Select(b => b.Where(l => !char.IsWhiteSpace(l.C)).ToList()).Where(b => b.Count > 0).ToList()).ToList();
        var used = lines.Select(pl => pl.Select(b => new bool[b.Count]).ToList()).ToList();
        int pass = 0, present = 0, missing = 0;
        var report = new StringBuilder("page\talign\ttext\tresult\tdx\tdy\n");
        double maxDx = 0;
        // larger runs first, so short texts ("1", "EUR") cannot take the letters of a longer run
        foreach (var r in runs.OrderByDescending(r => Norm(r.Text).Length))
        {
            string want = Norm(r.Text);
            double best = double.MaxValue; (int li, int start, double dx, double dy) hit = (-1, -1, 0, 0);
            if (r.Page - 1 < lines.Count && want.Length > 0)
            {
                var pl = lines[r.Page - 1];
                for (int li = 0; li < pl.Count; li++)
                {
                    var b = pl[li];
                    double dy = b[0].Y - r.Y;
                    string have = new string(b.Select(l => l.C).ToArray());
                    for (int s = have.IndexOf(want, StringComparison.Ordinal); s >= 0; s = have.IndexOf(want, s + 1, StringComparison.Ordinal))
                    {
                        if (Enumerable.Range(s, want.Length).Any(i => used[r.Page - 1][li][i])) continue;
                        double x = r.Align == 'L' ? b[s].X0 : r.Align == 'R' ? b[s + want.Length - 1].X1 : (b[s].X0 + b[s + want.Length - 1].X1) / 2;
                        double dx = x - r.Anchor;
                        double cost = Math.Abs(dx) + 10 * Math.Abs(dy);   // prefer the right baseline, then the right x
                        if (cost < best) { best = cost; hit = (li, s, dx, dy); }
                    }
                }
            }
            string result;
            if (hit.li < 0) { missing++; result = "MISSING"; }
            else
            {
                present++;
                for (int i = hit.start; i < hit.start + want.Length; i++) used[r.Page - 1][hit.li][i] = true;
                bool ok = Math.Abs(hit.dx) <= 2.0 && Math.Abs(hit.dy) <= 1.2 * r.Size;
                if (ok) { pass++; maxDx = Math.Max(maxDx, Math.Abs(hit.dx)); }
                result = ok ? "PASS" : "MOVED";
            }
            report.Append($"{r.Page}\t{r.Align}\t{r.Text}\t{result}\t{hit.dx.ToString("F2", Inv)}\t{hit.dy.ToString("F2", Inv)}\n");
        }
        int extra = lines.SelectMany((pl, p) => pl.SelectMany((b, li) => b.Where((l, i) => !used[p][li][i]))).Count();
        if (reportTsv != null) File.WriteAllText(reportTsv, report.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"{Path.GetFileName(pdf)}: runs {runs.Count}, level 2 pass {pass} ({100.0 * pass / Math.Max(1, runs.Count):F1} %), " +
                          $"content present {present}, missing {missing}, unmatched PDF letters {extra}, max |dx| of passing runs {maxDx:F2} pt");
        return 0;
    }

    // K15: images in a PDF with their position (for extracting embedded report pictures from a Crystal export)
    static void Images(string pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        foreach (var p in doc.GetPages())
            foreach (var img in p.GetImages())
            {
                bool png = img.TryGetPng(out var pngBytes);
                Console.WriteLine($"{p.Number}	{img.Bounds.Left:F1}	{p.Height - img.Bounds.Top:F1}	{img.Bounds.Width:F1}	{img.Bounds.Height:F1}	{img.WidthInSamples}x{img.HeightInSamples}	{img.RawBytes.Length}	png={png}");
            }
    }
}
