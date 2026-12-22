using System;
using System.Collections.Generic;
using System.IO;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// Writes a Page Model as PDF or PDF/A-3b without PDFsharp (doc/pdf_writer_spec.md). In progress (WP31): <see cref="PdfRenderer"/>
    /// still uses PDFsharp, and only tests and benchmarks call this class.
    /// </summary>
    internal static class PageModelPdfWriter
    {
        public const string Producer = "SimpleReports";

        /// <summary>Everything that can be wrong is checked before the first byte is written.</summary>
        public static void Render(PageModelDocument model, Stream output, PdfOptions options)
        {
            Diagnostic[] errors = PdfOptionsValidator.Validate(options, out string? facturXLevel);
            if (errors.Length > 0) throw new ReportException(errors);
            if (!string.Equals(model.Version.Split('.')[0], PageModelDocument.CurrentVersion.Split('.')[0], StringComparison.Ordinal))
                throw Error(DiagnosticCodes.UnknownPageModelVersion, "Unknown Page Model major version " + model.Version + ".");
            if (model.Pages.Count == 0)
                throw Error(DiagnosticCodes.NoPages, "The report has no pages: there are no records, and it suppresses printing then (suppressIfNoRecords). A PDF needs at least one page.");
            foreach (FontEntry font in model.Fonts) FontCache.Get(font);

            Dictionary<string, PdfImage> images = PdfImage.Load(model.Images);

            var extras = new DocumentExtras(options, facturXLevel);
            var file = new PdfFileWriter(output);
            using (var hash = new ContentHash())
            {
                int catalog = file.NewObject(), info = file.NewObject(), tree = file.NewObject(), resources = file.NewObject();
                string title = options.Title ?? model.Report;
                hash.Add(title);
                hash.Add(options.Author ?? "");

                var entries = new Dictionary<string, FontEntry>(StringComparer.Ordinal);
                foreach (FontEntry entry in model.Fonts) entries[entry.Id] = entry;
                var fonts = new Dictionary<string, PdfFont>(StringComparer.Ordinal);
                var byContent = new Dictionary<string, PdfFont>(StringComparer.Ordinal);
                var fontOrder = new List<PdfFont>();
                PdfFont Font(string id)
                {
                    if (fonts.TryGetValue(id, out PdfFont? font)) return font;
                    // Two IDs may name the same font; it is embedded once.
                    FontEntry entry = entries[id];
                    string key = FontCache.Key(entry);
                    if (!byContent.TryGetValue(key, out font))
                    {
                        font = new PdfFont(FontCache.Get(entry), fontOrder.Count, file.NewObject());
                        byContent.Add(key, font);
                        fontOrder.Add(font);
                    }
                    fonts.Add(id, font);
                    return font;
                }

                // An image nobody draws stays out of the file.
                var imageOrder = new List<PdfImage>();
                PdfImage Image(string id)
                {
                    PdfImage image = images[id];
                    if (image.Id >= 0) return image;
                    image.Id = imageOrder.Count;
                    image.Object = file.NewObject();
                    imageOrder.Add(image);
                    return image;
                }

                var buffer = new PdfBuffer(1 << 16);
                var size = new PdfBuffer(64);
                var content = new PageContent(buffer, Font, Image);
                var pages = new List<int>(model.Pages.Count);
                foreach (Page page in model.Pages)
                {
                    content.Write(page);
                    size.Clear();
                    size.Number(page.Width).Text(" ").Number(page.Height);
                    hash.Add(size.Data, size.Length);
                    hash.Add(buffer.Data, buffer.Length);

                    int id = file.NewObject(), stream = file.NewObject();
                    pages.Add(id);
                    file.Begin(id).Text("<</Type/Page/Parent ").Reference(tree).Text("/MediaBox[0 0 ").Bytes(size.Data, size.Length)
                        .Text("]/Resources ").Reference(resources).Text("/Contents ").Reference(stream)
                        .Text(extras.IsPdfA ? "/Group<</Type/Group/S/Transparency/CS/DeviceRGB>>>>" : ">>");
                    file.End();
                    file.Stream(stream, "", buffer.Data, buffer.Length, PdfCompression.Small);
                }
                foreach (PdfFont font in fontOrder) font.Write(file, hash);
                foreach (PdfImage image in imageOrder) image.Write(file, hash, !extras.IsPdfA);
                extras.Write(file, hash);

                PdfBuffer b = file.Begin(resources).Text("<</Font<<");
                foreach (PdfFont font in fontOrder) b.Text("/F").Integer(font.Id).Text(" ").Reference(font.Id);
                b.Text(">>");
                if (imageOrder.Count > 0)
                {
                    b.Text("/XObject<<");
                    foreach (PdfImage image in imageOrder) b.Text("/I").Integer(image.Id).Text(" ").Reference(image.Object);
                    b.Text(">>");
                }
                b.Text(">>");
                file.End();

                b = file.Begin(tree).Text("<</Type/Pages/Count ").Integer(pages.Count).Text("/Kids[");
                foreach (int id in pages) b.Reference(id).Text("\n");
                b.Text("]>>");
                file.End();

                file.Begin(catalog).Text("<</Type/Catalog/Pages ").Reference(tree).Bytes(extras.Catalog.Data, extras.Catalog.Length).Text(">>");
                file.End();

                b = file.Begin(info).Text("<</Title").TextString(title);
                if (!string.IsNullOrEmpty(options.Author)) b.Text("/Author").TextString(options.Author!);
                b.Text("/Creator(SimpleReports)/Producer").TextString(Producer).Text("/CreationDate").TextString(extras.Date).Text("/ModDate").TextString(extras.Date).Text(">>");
                file.End();

                byte[] contentHash = hash.Finish();
                extras.WriteMetadata(file, title, contentHash);
                file.Finish(catalog, info, BitConverter.ToString(contentHash, 0, 16).Replace("-", ""));
            }
        }

        private static ReportException Error(string code, string message) =>
            new ReportException(new[] { new Diagnostic(code, DiagnosticSeverity.Error, message, SourceLocation.None) });
    }
}
