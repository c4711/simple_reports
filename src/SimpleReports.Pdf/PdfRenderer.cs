using System.IO;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Pdf.Writer;

namespace SimpleReports.Pdf
{
    /// <summary>
    /// Draws a Page Model as PDF or PDF/A-3b (architecture §9.1). Every text line sits at its Page Model position; nothing
    /// is measured here. The same input gives the same bytes. Safe to call from several threads.
    /// </summary>
    public static class PdfRenderer
    {
        /// <summary>Validates <paramref name="options"/> upfront and returns any <c>SR5050</c>–<c>SR5055</c> diagnostics.</summary>
        public static Diagnostic[] ValidateOptions(PdfOptions options) =>
            PdfOptionsValidator.Validate(options, out _);

        public static void Render(PageModelDocument model, Stream output, PdfOptions options) =>
            PageModelPdfWriter.Render(model, output, options);
    }
}
