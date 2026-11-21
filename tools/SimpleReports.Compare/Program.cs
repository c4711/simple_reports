using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Compare;

// sr-compare: first cut of `sr diff` levels 1 and 2 (spec §8.3, AD35; WP14 builds on it).
//   sr-compare diff <reference.pdf> <ours.pagemodel.json> [<out dir>]
//   sr-compare batch <folder>     each subfolder holds crystal.pdf and ours.json; writes diff.tsv per folder and a summary
// Exit codes: 0 ok, 2 usage error.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length >= 3 && args[0] == "diff")
{
    DiffReport report = Run(args[1], args[2], args.Length > 3 ? args[3] : null);
    Console.WriteLine(Summary(Path.GetFileName(args[1]), report));
    return 0;
}
if (args.Length == 2 && args[0] == "batch")
{
    var lines = new List<string> { "report\tref pages\tour pages\tlevel 1\truns\tpass\tlevel 2\tmoved\tother page\tmissing\textra glyphs" };
    foreach (string dir in Directory.GetDirectories(args[1]).OrderBy(d => d, StringComparer.Ordinal))
    {
        string pdf = Path.Combine(dir, "crystal.pdf"), json = Path.Combine(dir, "ours.json");
        if (!File.Exists(pdf) || !File.Exists(json)) continue;
        DiffReport r = Run(pdf, json, dir);
        string name = Path.GetFileName(dir);
        Console.WriteLine(Summary(name, r));
        lines.Add(string.Join("\t", name, r.ReferencePages, r.OurPages, r.Level1Pass ? "PASS" : "FAIL", r.Runs.Count, r.Passed,
            (100 * r.Level2Score).ToString("F1"), Count(r, RunResult.Moved), Count(r, RunResult.OtherPage), Count(r, RunResult.Missing), r.ExtraGlyphs));
    }
    File.WriteAllLines(Path.Combine(args[1], "summary.tsv"), lines, new UTF8Encoding(false));
    return 0;
}
Console.Error.WriteLine("usage: sr-compare diff <reference.pdf> <ours.json> [<out dir>] | sr-compare batch <folder>");
return 2;

static DiffReport Run(string pdf, string json, string? outDir)
{
    IReadOnlyList<ExpectedRun> runs = TextDiff.ReadPageModel(json, out int pages);
    DiffReport report = TextDiff.Diff(runs, pages, TextDiff.ReadPdf(pdf));
    if (outDir != null)
    {
        var sb = new StringBuilder("page\tfound page\tresult\tdx\tdy\tx\tbaseline\tsize\ttext\tsource\n");
        foreach (RunOutcome o in report.Runs.OrderBy(o => o.Run.Page).ThenBy(o => o.Run.Baseline).ThenBy(o => o.Run.X))
            sb.Append(string.Join("\t", o.Run.Page, o.FoundPage, o.Result, o.Dx.ToString("F2"), o.Dy.ToString("F2"),
                o.Run.X.ToString("F2"), o.Run.Baseline.ToString("F2"), o.Run.Size.ToString("F1"), o.Run.Text, o.Run.Source)).Append('\n');
        File.WriteAllText(Path.Combine(outDir, "diff.tsv"), sb.ToString(), new UTF8Encoding(false));
    }
    return report;
}

static int Count(DiffReport r, RunResult result) => r.Runs.Count(o => o.Result == result);

static string Summary(string name, DiffReport r) =>
    $"{name}: level 1 {(r.Level1Pass ? "PASS" : "FAIL")} (pages {r.OurPages} vs {r.ReferencePages}); " +
    $"level 2 {100 * r.Level2Score:F1} % ({r.Passed}/{r.Runs.Count}); moved {Count(r, RunResult.Moved)}, " +
    $"other page {Count(r, RunResult.OtherPage)}, missing {Count(r, RunResult.Missing)}; extra glyphs {r.ExtraGlyphs} of {r.ReferenceGlyphs}";
