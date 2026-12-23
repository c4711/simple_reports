using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SimpleReports.Compare
{
    /// <summary>One line of a batch summary: a report and its HTML report (relative path), or why it could not be compared.</summary>
    internal sealed record BatchEntry(string Name, DiffReport? Report, string? Html, string? Error)
    {
        public bool Pass => Report != null && Report.Pass;
    }

    /// <summary>The JSON, HTML and TSV outputs of <c>sr diff</c> (AD35). The HTML files need no other file.</summary>
    internal static class DiffOutput
    {
        // ------------------------------------------------------------------ JSON

        public static string Json(DiffReport r)
        {
            var buffer = new MemoryStream();
            using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                json.WriteStartObject();
                json.WriteNumber("version", 1);
                json.WriteString("name", r.Name);
                json.WriteString("reference", r.ReferenceFile);
                json.WriteString("ours", r.OursFile);
                json.WriteBoolean("pass", r.Pass);
                json.WriteStartArray("notes");
                foreach (string note in r.Notes) json.WriteStringValue(note);
                json.WriteEndArray();

                json.WriteStartObject("level1");
                json.WriteBoolean("pass", r.Level1Pass);
                json.WriteNumber("ourPages", r.OurPages);
                json.WriteNumber("referencePages", r.ReferencePages);
                json.WriteStartArray("sections");
                foreach (SectionDifference d in r.Sections)
                {
                    json.WriteStartObject();
                    json.WriteNumber("page", d.Page);
                    json.WriteString("ours", d.Ours);
                    json.WriteString("reference", d.Reference);
                    json.WriteEndObject();
                }
                json.WriteEndArray();
                json.WriteEndObject();

                json.WriteStartObject("level2");
                json.WriteBoolean("pass", r.Level2Pass);
                json.WriteNumber("score", Math.Round(r.Level2Score, 4));
                json.WriteNumber("runs", r.Runs);
                foreach (RunResult result in Enum.GetValues<RunResult>()) json.WriteNumber(Name(result), r.Count(result));
                json.WriteStartArray("differences");
                foreach (RunOutcome o in r.Text.Outcomes.Where(o => o.Result != RunResult.Pass))
                {
                    json.WriteStartObject();
                    json.WriteString("result", Name(o.Result));
                    json.WriteNumber("page", o.Run.Page);
                    json.WriteNumber("x", Math.Round(o.Run.X, 2));
                    json.WriteNumber("baseline", Math.Round(o.Run.Baseline, 2));
                    json.WriteString("text", o.Run.Text);
                    json.WriteString("source", o.Run.Source);
                    if (o.Result == RunResult.Missing) json.WriteString("referenceText", o.ReferenceText);
                    else
                    {
                        json.WriteNumber("foundPage", o.FoundPage);
                        json.WriteNumber("dx", Math.Round(o.Dx, 2));
                        json.WriteNumber("dy", Math.Round(o.Dy, 2));
                    }
                    json.WriteEndObject();
                }
                json.WriteEndArray();
                json.WriteEndObject();

                json.WriteStartObject("content");
                json.WriteBoolean("pass", r.ContentPass);
                json.WriteNumber("missing", r.Count(RunResult.Missing));
                json.WriteNumber("extraGlyphs", r.Text.ExtraGlyphs);
                json.WriteNumber("referenceGlyphs", r.Text.Glyphs);
                json.WriteStartArray("extra");
                foreach (ExtraText e in r.Text.Extra)
                {
                    json.WriteStartObject();
                    json.WriteNumber("page", e.Page);
                    json.WriteNumber("x", Math.Round(e.X, 2));
                    json.WriteNumber("baseline", Math.Round(e.Y, 2));
                    json.WriteString("text", e.Text);
                    json.WriteEndObject();
                }
                json.WriteEndArray();
                json.WriteEndObject();

                json.WriteStartObject("lines");
                json.WriteBoolean("pass", r.LinesPass);
                json.WriteStartArray("differences");
                foreach (LineDifference d in r.Lines)
                {
                    json.WriteStartObject();
                    json.WriteString("onlyIn", d.Ours ? "ours" : "reference");
                    json.WriteNumber("page", d.Page);
                    json.WriteString("direction", d.Part.Vertical ? "vertical" : "horizontal");
                    json.WriteNumber("at", Math.Round(d.Part.At, 2));
                    json.WriteNumber("from", Math.Round(d.Part.From, 2));
                    json.WriteNumber("to", Math.Round(d.Part.To, 2));
                    if (d.Part.Source != null) json.WriteString("source", d.Part.Source);
                    json.WriteEndObject();
                }
                json.WriteEndArray();
                json.WriteEndObject();

                if (r.Pixels == null) json.WriteNull("level3");
                else
                {
                    json.WriteStartObject("level3");
                    if (r.PixelScore == null) json.WriteNull("score");
                    else json.WriteNumber("score", Math.Round(r.PixelScore.Value, 4));
                    json.WriteNumber("dpi", r.Dpi);
                    json.WriteStartArray("pages");
                    foreach (PixelPage p in r.Pixels)
                    {
                        json.WriteStartObject();
                        json.WriteNumber("page", p.Page);
                        json.WriteNumber("score", Math.Round(p.Score, 4));
                        json.WriteEndObject();
                    }
                    json.WriteEndArray();
                    json.WriteEndObject();
                }
                json.WriteEndObject();
            }
            return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
        }

        private static string Name(RunResult result) => result switch
        {
            RunResult.Pass => "pass",
            RunResult.Moved => "moved",
            RunResult.OtherPage => "otherPage",
            RunResult.LineBreak => "lineBreak",
            _ => "missing",
        };

        // ------------------------------------------------------------------ HTML

        public static string Html(DiffReport r)
        {
            var html = new StringBuilder();
            Head(html, "Diff " + r.Name);
            html.Append("<h1>").Append(E(r.Name)).Append(' ').Append(Badge(r.Pass)).Append("</h1>\n");
            html.Append("<p class=\"muted\">Reference ").Append(E(r.ReferenceFile)).Append("<br>Ours ").Append(E(r.OursFile)).Append("</p>\n");
            foreach (string note in r.Notes) html.Append("<p class=\"note\">").Append(E(note)).Append("</p>\n");

            html.Append("<table><tr><th>Level</th><th>Result</th><th>Figures</th></tr>\n");
            Row(html, "1 Pages and sections", Badge(r.Level1Pass), "pages " + N(r.OurPages) + ", reference " + N(r.ReferencePages) + "; pages with other sections " + N(r.Sections.Count));
            Row(html, "2 Text positions", Badge(r.Level2Pass), DiffReport.Percent(r.Level2Score) + " of " + N(r.Runs) + " runs within 2 pt and one line (90 % required); moved "
                + N(r.Count(RunResult.Moved)) + ", other page " + N(r.Count(RunResult.OtherPage)) + ", line breaks " + N(r.Count(RunResult.LineBreak)));
            Row(html, "Content", Badge(r.ContentPass), "missing runs " + N(r.Count(RunResult.Missing)) + "; extra glyphs " + N(r.Text.ExtraGlyphs) + " of " + N(r.Text.Glyphs));
            Row(html, "Lines and boxes", Badge(r.LinesPass), "only ours " + N(r.Lines.Count(l => l.Ours)) + "; only the reference " + N(r.Lines.Count(l => !l.Ours)));
            Row(html, "3 Pixels", "<span class=\"muted\">info</span>",
                r.PixelScore == null ? "not compared" : DiffReport.Percent(r.PixelScore.Value) + " of the printed pixels agree (" + N(r.Dpi) + " dpi)");
            html.Append("</table>\n");

            List<RunOutcome> errors = r.Text.Outcomes.Where(o => o.Result != RunResult.Pass && o.Result != RunResult.LineBreak).ToList();
            List<RunOutcome> breaks = r.Text.Outcomes.Where(o => o.Result == RunResult.LineBreak).ToList();
            List<int> pages = r.PagesWithDifferences().Union(r.Pixels?.Where(p => p.Png != null).Select(p => p.Page) ?? Enumerable.Empty<int>()).OrderBy(p => p).ToList();
            if (!r.PagesWithDifferences().Any()) html.Append("<p>No differences in sections, text and lines.</p>\n");
            if (pages.Count > 1) html.Append("<p>Pages: ").Append(string.Join(" ", pages.Select(p => "<a href=\"#p" + N(p) + "\">" + N(p) + "</a>"))).Append("</p>\n");

            foreach (int page in pages)
            {
                html.Append("<h2 id=\"p").Append(N(page)).Append("\">Page ").Append(N(page)).Append("</h2>\n");
                foreach (SectionDifference d in r.Sections.Where(d => d.Page == page))
                    html.Append("<p><b>Sections</b><br>ours: ").Append(E(d.Ours)).Append("<br>reference: ").Append(E(d.Reference)).Append("</p>\n");

                List<RunOutcome> here = errors.Where(o => o.Run.Page == page).OrderBy(o => o.Run.Baseline).ThenBy(o => o.Run.X).ToList();
                if (here.Count > 0)
                {
                    html.Append("<table><tr><th>Result</th><th>Our text</th><th>Reference</th><th>x</th><th>Baseline</th><th>Element</th></tr>\n");
                    foreach (RunOutcome o in here)
                        html.Append("<tr class=\"").Append(Name(o.Result)).Append("\"><td>").Append(Label(o)).Append("</td><td>").Append(E(o.Run.Text)).Append("</td><td>")
                            .Append(E(o.Result == RunResult.Missing ? o.ReferenceText ?? "(nothing)" : "dx " + F(o.Dx) + ", dy " + F(o.Dy))).Append("</td><td class=\"n\">")
                            .Append(F(o.Run.X)).Append("</td><td class=\"n\">").Append(F(o.Run.Baseline)).Append("</td><td>").Append(E(Element(o.Run))).Append("</td></tr>\n");
                    html.Append("</table>\n");
                }

                List<ExtraText> extra = r.Text.Extra.Where(e => e.Page == page).ToList();
                if (extra.Count > 0)
                {
                    html.Append("<table><tr><th>Only in the reference</th><th>x</th><th>Baseline</th></tr>\n");
                    foreach (ExtraText e in extra)
                        html.Append("<tr class=\"missing\"><td>").Append(E(e.Text)).Append("</td><td class=\"n\">").Append(F(e.X)).Append("</td><td class=\"n\">").Append(F(e.Y)).Append("</td></tr>\n");
                    html.Append("</table>\n");
                }

                List<LineDifference> lines = r.Lines.Where(l => l.Page == page).ToList();
                if (lines.Count > 0)
                {
                    html.Append("<table><tr><th>Line or box edge only in</th><th>Direction</th><th>At</th><th>From</th><th>To</th><th>Element</th></tr>\n");
                    foreach (LineDifference d in lines)
                    {
                        (string section, string element) = SectionSequence.Split(d.Part.Source);
                        html.Append("<tr class=\"missing\"><td>").Append(d.Ours ? "ours" : "the reference").Append("</td><td>").Append(d.Part.Vertical ? "vertical" : "horizontal")
                            .Append("</td><td class=\"n\">").Append(F(d.Part.At)).Append("</td><td class=\"n\">").Append(F(d.Part.From)).Append("</td><td class=\"n\">").Append(F(d.Part.To))
                            .Append("</td><td>").Append(E(element.Length == 0 ? section : section + "/" + element)).Append("</td></tr>\n");
                    }
                    html.Append("</table>\n");
                }

                List<RunOutcome> broken = breaks.Where(o => o.Run.Page == page).ToList();
                if (broken.Count > 0)
                {
                    html.Append("<table><tr><th>Lines broken differently (the text is complete)</th><th>Element</th></tr>\n");
                    foreach (RunOutcome o in broken)
                        html.Append("<tr><td>").Append(E(o.Run.Text)).Append("</td><td>").Append(E(Element(o.Run))).Append("</td></tr>\n");
                    html.Append("</table>\n");
                }

                PixelPage? pixels = r.Pixels?.FirstOrDefault(p => p.Page == page);
                if (pixels == null) continue;
                html.Append("<p>Pixels: ").Append(DiffReport.Percent(pixels.Score)).Append(" agree.");
                if (pixels.Png != null)
                    html.Append(" <span class=\"muted\">Gray: both; <span class=\"red\">red</span>: reference only; <span class=\"blue\">blue</span>: ours only.</span></p>\n<img alt=\"Page ")
                        .Append(N(page)).Append("\" src=\"data:image/png;base64,").Append(Convert.ToBase64String(pixels.Png)).Append("\">\n");
                else html.Append("</p>\n");
            }
            return html.Append("</body></html>\n").ToString();
        }

        // ------------------------------------------------------------------ batch summary

        private static readonly string[] Columns =
        {
            "report", "result", "our pages", "ref pages", "level 1", "runs", "pass", "level 2", "moved", "other page", "line breaks", "content", "missing", "extra glyphs", "lines", "pixels", "error",
        };

        private static string[] Cells(BatchEntry e)
        {
            DiffReport? r = e.Report;
            if (r == null) return new[] { e.Name, "ERROR", "", "", "", "", "", "", "", "", "", "", "", "", "", "", e.Error ?? "" };
            return new[]
            {
                e.Name, DiffReport.Word(r.Pass), N(r.OurPages), N(r.ReferencePages), DiffReport.Word(r.Level1Pass), N(r.Runs), N(r.Count(RunResult.Pass)), DiffReport.Percent(r.Level2Score),
                N(r.Count(RunResult.Moved)), N(r.Count(RunResult.OtherPage)), N(r.Count(RunResult.LineBreak)), DiffReport.Word(r.ContentPass), N(r.Count(RunResult.Missing)),
                N(r.Text.ExtraGlyphs), r.LinesPass ? DiffReport.Word(true) : N(r.Lines.Count), r.PixelScore == null ? "" : DiffReport.Percent(r.PixelScore.Value), "",
            };
        }

        public static string SummaryTsv(IReadOnlyList<BatchEntry> entries)
        {
            var text = new StringBuilder(string.Join("\t", Columns)).Append('\n');
            foreach (BatchEntry e in entries)
                text.Append(string.Join("\t", Cells(e).Select(c => c.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')))).Append('\n');
            return text.ToString();
        }

        public static string SummaryHtml(string title, IReadOnlyList<BatchEntry> entries)
        {
            var html = new StringBuilder();
            Head(html, title);
            html.Append("<h1>").Append(E(title)).Append("</h1>\n<p>").Append(N(entries.Count(e => e.Pass))).Append(" of ").Append(N(entries.Count)).Append(" pass.</p>\n<table><tr>");
            foreach (string column in Columns) html.Append("<th>").Append(E(column)).Append("</th>");
            html.Append("</tr>\n");
            foreach (BatchEntry e in entries)
            {
                string[] cells = Cells(e);
                string link = e.Html == null ? E(e.Name) : "<a href=\"" + E(string.Join("/", e.Html.Split('\\', '/').Select(Uri.EscapeDataString))) + "\">" + E(e.Name) + "</a>";
                html.Append("<tr><td>").Append(link).Append("</td><td>").Append(e.Report == null ? "<span class=\"fail\">ERROR</span>" : Badge(e.Pass)).Append("</td>");
                foreach (string cell in cells.Skip(2)) html.Append("<td class=\"n\">").Append(E(cell)).Append("</td>");
                html.Append("</tr>\n");
            }
            return html.Append("</table>\n</body></html>\n").ToString();
        }

        // ------------------------------------------------------------------ helpers

        private static string Label(RunOutcome o) => o.Result switch
        {
            RunResult.Moved => "moved",
            RunResult.OtherPage => "on page " + N(o.FoundPage),
            _ => o.ReferenceText == null ? "missing" : "other text",
        };

        private static string Element(ExpectedRun run)
        {
            (string section, string element) = SectionSequence.Split(run.Source);
            return element.Length == 0 ? section : section + "/" + element;
        }

        private static void Row(StringBuilder html, string level, string result, string figures) =>
            html.Append("<tr><td>").Append(E(level)).Append("</td><td>").Append(result).Append("</td><td>").Append(E(figures)).Append("</td></tr>\n");

        private static string Badge(bool pass) => pass ? "<span class=\"pass\">PASS</span>" : "<span class=\"fail\">FAIL</span>";

        private static string E(string text) => WebUtility.HtmlEncode(text);

        private static string N(int n) => DiffReport.Number(n);

        private static string F(double v) => v.ToString("F2", CultureInfo.InvariantCulture);

        private static void Head(StringBuilder html, string title) => html.Append("<!doctype html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>").Append(E(title)).Append(@"</title>
<style>
body { font: 14px/1.45 'Segoe UI', system-ui, sans-serif; margin: 24px; color: #1c1c1c; background: #fff; }
h1 { font-size: 22px; } h2 { font-size: 17px; margin-top: 28px; border-top: 1px solid #ddd; padding-top: 12px; }
table { border-collapse: collapse; margin: 8px 0 14px; } th, td { border: 1px solid #ccc; padding: 3px 8px; text-align: left; vertical-align: top; } th { background: #f2f2f2; }
td.n { text-align: right; font-variant-numeric: tabular-nums; }
.muted { color: #666; } .note { color: #7a5200; } .red { color: #d92626; } .blue { color: #1f6fd9; }
.pass, .fail { border-radius: 3px; padding: 1px 7px; font-weight: 600; font-size: 0.8em; color: #fff; } .pass { background: #1d7a3a; } .fail { background: #b3261e; }
tr.missing td:first-child { background: #fbe3e1; } tr.moved td:first-child { background: #fff3d6; } tr.otherPage td:first-child { background: #e3edfb; }
img { max-width: 100%; border: 1px solid #ccc; }
</style></head><body>
");
    }
}
