using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimpleReports.Benchmarks;
using SimpleReports.Facade.Tests;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
using SimpleReports.Tests;

namespace SimpleReports.PdfVisual.Tests
{
    /// <summary>
    /// What both renderers draw: every sample and golden report, the first page of the performance scenarios, and a page
    /// of shapes and text decorations.
    /// </summary>
    internal static class VisualDocuments
    {
        private const string Shapes = "shapes";

        private static readonly string[] Scenarios = { "PW-S01", "PW-S02", "PW-S04", "PW-S06", "PW-S07", "PW-S09", "PW-S10", "PW-S11", "PW-S12", "PW-S17", "PW-S18" };

        /// <summary>
        /// Documents the new writer cannot draw yet (images, WP31.6). The tests expect it to refuse them, so a closed gap
        /// must leave the list; empty by WP31.7.
        /// </summary>
        private static readonly HashSet<string> Gaps = new HashSet<string>
        {
            "06_text_and_graphics", "lay12_images", "PW-S01", "PW-S09", "PW-S10", "PW-S11", "PW-S12", "PW-S17", "PW-S18",
        };

        public static IEnumerable<string> Names => Samples.Names.Concat(Scenarios).Append(Shapes);

        public static PageModelDocument Model(string name, PdfScenarios scenarios)
        {
            if (name == Shapes) return ShapesPage();
            if (Scenarios.Contains(name))
            {
                PageModelDocument all = scenarios.All().Single(s => s.Id == name).Documents()[0];
                return new PageModelDocument(all.Report, all.Fonts, all.Images, all.Pages.Take(name == "PW-S18" ? 3 : 1).ToArray());
            }
            string json = Samples.Load(Samples.Engine(), name).DumpLayout();
            return PageModelJsonReader.Read(json, new[] { TestPaths.Fonts, Samples.GoldenFolder, Path.Combine(Samples.FeatureFolder, "images"), Samples.FeatureFolder });
        }

        /// <summary>Both PDFs, or null when the document is on the list of gaps (and the writer does refuse it).</summary>
        public static (byte[] Reference, byte[] Ours)? Render(string name, PageModelDocument model)
        {
            var options = new PdfOptions(Samples.Now);
            var ours = new MemoryStream();
            if (Gaps.Contains(name))
            {
                Xunit.Assert.Throws<NotSupportedException>(() => Pdf.Writer.PageModelPdfWriter.Render(model, ours, options));
                return null;
            }
            Pdf.Writer.PageModelPdfWriter.Render(model, ours, options);
            var reference = new MemoryStream();
            PdfSharpBaseline.PdfRenderer.Render(model, reference, options);
            return (reference.ToArray(), ours.ToArray());
        }

        private static PageModelDocument ShapesPage()
        {
            FontEntry Font(string id, string file)
            {
                string path = Path.Combine(TestPaths.Fonts, file + ".ttf");
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    return new FontEntry(id, file, false, false, path, "sha256:" + Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(path))).ToLowerInvariant());
            }
            var items = new List<PageItem>();
            double y = 30;
            // The styles take turns: PDFsharp keeps the dash length of the line before when only the width changes (WP31-Q5).
            foreach (double width in new[] { 0, 0.25, 0.5, 1, 1.5, 3 })
                foreach (string style in new[] { "solid", "dash", "dot" })
                {
                    items.Add(new LineItem(30, y, 200, y, width, "#0000FF", style, null));
                    items.Add(new LineItem(210, y, 260, y + 10, width, "#C00000", style, null));
                    y += 12;
                }
            y = 30;
            foreach (double radius in new[] { 0, 3, 10, 20, 35 })
            {
                items.Add(new RectItem(300, y, 60, 40, "#000000", 1, "solid", null, radius, null));
                items.Add(new RectItem(380, y, 60, 40, "#008000", 2, "dash", "#FFEE00", radius, null));
                items.Add(new RectItem(460, y, 60, 40, null, 0, "solid", "#E0E0FF", radius, null));
                items.Add(new RectItem(530, y, 40, 40, "#800080", 0.5, "dot", "#FFFFFF", radius, null));
                y += 50;
            }
            y = 320;
            foreach (string font in new[] { "f1", "f2" })
                foreach (double size in new[] { 7, 10, 24 })
                {
                    items.Add(new TextItem(30, y, font, size, "#102030", "AVATAR underlined, Wort.", 200, true, false, null, null));
                    items.Add(new TextItem(320, y, font, size, "#A02030", " struck Tel. ", 200, false, true, null, null));
                    y += 2 * size;
                    items.Add(new TextItem(30, y, font, size, "#000000", "Both, and clipped", 200, true, true, new Rect(32, y - size / 2, 3 * size, size / 2 + 1), null));
                    y += 2 * size;
                }
            items.Add(new RectItem(30, y, 300, 0, "#000000", 1, "solid", null, 0, null));
            items.Add(new TextItem(30, y + 20, "f1", 10, "#000000", "Text after a clip", 100, false, null, null));
            return new PageModelDocument(Shapes, new[] { Font("f1", "LiberationSans-Regular"), Font("f2", "LiberationSerif-Italic") }, new[] { new Page(1, 1, 595.28, 841.89, false, items) });
        }
    }
}
