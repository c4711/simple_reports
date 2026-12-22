using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SimpleReports.PageModel;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// Writes a Page Model as PDF without PDFsharp (doc/pdf_writer_spec.md). In progress (WP31): <see cref="PdfRenderer"/>
    /// still uses PDFsharp, and only tests and benchmarks call this class.
    /// </summary>
    internal static class PageModelPdfWriter
    {
        public static void Render(PageModelDocument model, Stream output, PdfOptions options)
        {
            if (options.Conformance != PdfConformance.Standard || options.Attachments.Length > 0) throw PageContent.Gap("PDF/A and attachments");

            Dictionary<string, PdfImage> images = PdfImage.Load(model.Images);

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
                        .Text("]/Resources ").Reference(resources).Text("/Contents ").Reference(stream).Text(">>");
                    file.End();
                    file.Stream(stream, "", buffer.Data, buffer.Length, PdfCompression.Small);
                }
                foreach (PdfFont font in fontOrder) font.Write(file, hash);
                foreach (PdfImage image in imageOrder) image.Write(file, hash);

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

                file.Begin(catalog).Text("<</Type/Catalog/Pages ").Reference(tree).Text(">>");
                file.End();

                string date = "D:" + options.CreationDate.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                b = file.Begin(info).Text("<</Title").TextString(title);
                if (!string.IsNullOrEmpty(options.Author)) b.Text("/Author").TextString(options.Author!);
                b.Text("/Creator(SimpleReports)/Producer(SimpleReports)/CreationDate").TextString(date).Text("/ModDate").TextString(date).Text(">>");
                file.End();

                file.Finish(catalog, info, BitConverter.ToString(hash.Finish(), 0, 16).Replace("-", ""));
            }
        }
    }
}
