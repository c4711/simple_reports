using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// Synthetic reports in the frame of the WP8 Crystal cases (spikes/WP8_layout, as K4): US Letter, 0.25 in margins,
    /// report header 29.25 pt (SAP's blank template), page header and footer 30 pt with markers, report footer 30 pt;
    /// one table T(id, g, txt, n). Lengths are given in twips, as in the Crystal generator.
    /// </summary>
    internal static class LayoutKit
    {
        /// <summary>The Windows fonts folder when it has Arial and Times New Roman (the Crystal comparisons need their metrics).</summary>
        public static readonly string? WindowsFonts = FindWindowsFonts();

        private static string? FindWindowsFonts()
        {
            string windir = Environment.GetEnvironmentVariable("WINDIR") ?? "";
            string folder = Path.Combine(windir, "Fonts");
            return windir.Length > 0 && File.Exists(Path.Combine(folder, "arial.ttf")) && File.Exists(Path.Combine(folder, "times.ttf")) ? folder : null;
        }

        public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
        public static readonly DateTime Now = new DateTime(2026, 11, 24, 9, 0, 0);

        public const string Data = @"<Data><Table name=""T"" alias=""T""><Field name=""id"" type=""number""/><Field name=""g"" type=""string""/>"
            + @"<Field name=""txt"" type=""string""/><Field name=""n"" type=""string""/></Table></Data>";

        public static string Pt(int twips) => (twips / 20.0).ToString(CultureInfo.InvariantCulture);

        /// <summary>A report in the frame: <paramref name="body"/> goes between the page header and the report footer.</summary>
        public static string Frame(string name, string body, string head = "", string? reportHeader = null, string reportFooter = "", string pageFooter = "",
            string reportHeaderAttributes = "") =>
            "<Report xmlns=\"urn:simplereports:v1\" name=\"" + name + "\"><Page size=\"Letter\" margins=\"18 18 18 18\"/>" + Data + head + "<Sections>"
            + (reportHeader == null ? "<ReportHeader name=\"RH\" height=\"29.25\"/>" : "<ReportHeader name=\"RH\" " + reportHeaderAttributes + ">" + reportHeader + "</ReportHeader>")
            + "<PageHeader name=\"PH\" height=\"30\">" + Text("PH", 0, 0, 4000, 200, "PAGEHEADER", size: 8) + "</PageHeader>"
            + body
            + "<ReportFooter name=\"RF\" height=\"30\">" + reportFooter + "</ReportFooter>"
            + "<PageFooter name=\"PF\" height=\"30\">" + Text("PF", 0, 0, 4000, 200, "PAGEFOOTER", size: 8) + pageFooter + "</PageFooter>"
            + "</Sections></Report>";

        public static string Section(string kind, string name, int heightTw, string content, string attributes = "") =>
            "<" + kind + " name=\"" + name + "\" height=\"" + Pt(heightTw) + "\" " + attributes + ">" + content + "</" + kind + ">";

        /// <summary>A details section with the K4 spacer text.</summary>
        public static string Spacer(int heightTw) => Section("Details", "Spacer", heightTw, Text("SP", 0, 0, 4000, 200, "SPACER", size: 8));

        public static string Text(string name, int x, int y, int w, int h, string text, bool grow = false, bool keepTogether = false,
            int size = 10, string font = "Liberation Sans", string attributes = "", string inner = "") =>
            "<Text name=\"" + name + "\" x=\"" + Pt(x) + "\" y=\"" + Pt(y) + "\" w=\"" + Pt(w) + "\" h=\"" + Pt(h) + "\" font=\"" + font + "\" size=\""
            + size.ToString(CultureInfo.InvariantCulture) + "\" canGrow=\"" + Bool(grow) + "\" keepTogether=\"" + Bool(keepTogether) + "\" " + attributes + ">"
            + inner + SecurityElement.Escape(text) + "</Text>";

        public static string Field(string name, string formula, int x, int y, int w, int h, bool grow = false, bool keepTogether = false,
            int size = 10, string font = "Liberation Sans", string attributes = "") =>
            "<Field name=\"" + name + "\" x=\"" + Pt(x) + "\" y=\"" + Pt(y) + "\" w=\"" + Pt(w) + "\" h=\"" + Pt(h) + "\" font=\"" + font + "\" size=\""
            + size.ToString(CultureInfo.InvariantCulture) + "\" canGrow=\"" + Bool(grow) + "\" keepTogether=\"" + Bool(keepTogether) + "\" " + attributes
            + " value=\"" + SecurityElement.Escape(formula) + "\"/>";

        public static string Bool(bool b) => b ? "true" : "false";

        /// <summary>The numbered lines of the K4 texts: "A01 Zeile 1 von 40" …</summary>
        public static string Lines(string prefix, int n) =>
            string.Join("\n", Enumerable.Range(1, n).Select(i => prefix + i.ToString("D2", CultureInfo.InvariantCulture) + " Zeile " + i.ToString(CultureInfo.InvariantCulture)
                + " von " + n.ToString(CultureInfo.InvariantCulture)));

        public static RowSet Rows(IEnumerable<(int Id, string G, string Txt)> rows) => new RowSet(
            new[]
            {
                new RowField(new FieldRef("T", "id"), FieldType.Number),
                new RowField(new FieldRef("T", "g"), FieldType.String),
                new RowField(new FieldRef("T", "txt"), FieldType.String),
                new RowField(new FieldRef("T", "n"), FieldType.String),
            },
            rows.Select(r => new[] { Value.FromNumber(r.Id), Value.FromString(r.G), Value.FromString(r.Txt), Value.FromString(r.Id.ToString(CultureInfo.InvariantCulture)) }).ToList());

        /// <summary>As the generator's Table(n, prefix): rows 1..n in group G1, txt "R01 Zeile 1 von n".</summary>
        public static RowSet Table(int count, string prefix = "R") =>
            Rows(Enumerable.Range(1, count).Select(i => (i, "G1", prefix + i.ToString("D2", CultureInfo.InvariantCulture) + " Zeile " + i.ToString(CultureInfo.InvariantCulture)
                + " von " + count.ToString(CultureInfo.InvariantCulture))));

        /// <summary>As the generator's Grouped(sizes): groups GA, GB, … with txt "R001" …</summary>
        public static RowSet Grouped(params int[] sizes)
        {
            var rows = new List<(int, string, string)>();
            int id = 1;
            for (int g = 0; g < sizes.Length; g++)
                for (int k = 0; k < sizes[g]; k++, id++)
                    rows.Add((id, "G" + (char)('A' + g), "R" + id.ToString("D3", CultureInfo.InvariantCulture)));
            return Rows(rows);
        }

        /// <summary>Renders through the processor with the test fonts; asserts success.</summary>
        public static RenderResult Render(string xml, RowSet rows, IDictionary<string, RowSet>? subreports = null, string? folder = null, string? fonts = null,
            bool frames = false)
        {
            string dir = folder ?? Path.GetTempPath();
            string path = Path.Combine(dir, "sr-layout-" + Guid.NewGuid().ToString("N") + ".report.xml");
            File.WriteAllText(path, xml);
            try
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { fonts ?? TestPaths.Fonts }));
                ReportDefinition definition = processor.Load(path);
                var request = new RenderRequest(German, Now) { ElementFrames = frames };
                if (subreports != null)
                    foreach (var pair in subreports) request.SubreportProviders[pair.Key] = new InMemoryDataProvider(pair.Value);
                RenderResult result = processor.Render(definition, request, new InMemoryDataProvider(rows), CancellationToken.None);
                Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
                return result;
            }
            finally
            {
                File.Delete(path);
            }
        }

        public static List<TextItem> Texts(PageModelDocument model, int page) => model.Pages[page - 1].Items.OfType<TextItem>().ToList();

        public static TextItem Text(PageModelDocument model, int page, string text) => Texts(model, page).Single(t => t.Text == text);

        /// <summary>The texts of all pages as "page:text".</summary>
        public static List<string> Where(PageModelDocument model) =>
            model.Pages.SelectMany(p => p.Items.OfType<TextItem>().Select(t => p.Number.ToString(CultureInfo.InvariantCulture) + ":" + t.Text)).ToList();
    }

    /// <summary>
    /// A test that compares with Crystal's printout: it needs Arial and Times New Roman, whose vertical metrics the
    /// Liberation fonts do not share (line pitch 11.64 instead of 11.4 pt at 10 pt). Skipped where they are missing.
    /// </summary>
    public sealed class CrystalFactAttribute : FactAttribute
    {
        public CrystalFactAttribute()
        {
            if (LayoutKit.WindowsFonts == null) Skip = "Needs Arial and Times New Roman (Windows fonts folder).";
        }
    }

    /// <summary>The theory form of <see cref="CrystalFactAttribute"/>.</summary>
    public sealed class CrystalTheoryAttribute : TheoryAttribute
    {
        public CrystalTheoryAttribute()
        {
            if (LayoutKit.WindowsFonts == null) Skip = "Needs Arial and Times New Roman (Windows fonts folder).";
        }
    }
}
